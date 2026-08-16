using System.Buffers;
using System.Globalization;
using System.Security.Cryptography;
using CentroEducativo.Identity.Api.Application.Abstractions.Files;
using CentroEducativo.Identity.Api.Application.Files;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CentroEducativo.Identity.Api.Infrastructure.Files;

public sealed class LocalFileStorageService
    : IFileStorageService
{
    private readonly string _rootPath;
    private readonly string _stagingPath;
    private readonly FileStorageOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<LocalFileStorageService> _logger;

    public LocalFileStorageService(
        IOptions<FileStorageOptions> options,
        IWebHostEnvironment environment,
        TimeProvider timeProvider,
        ILogger<LocalFileStorageService> logger)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(logger);

        _options = options.Value;
        _timeProvider = timeProvider;
        _logger = logger;

        _rootPath = Path.GetFullPath(
            Path.IsPathRooted(_options.RootPath)
                ? _options.RootPath
                : Path.Combine(
                    environment.ContentRootPath,
                    _options.RootPath));

        if (!string.IsNullOrWhiteSpace(environment.WebRootPath))
        {
            string webRootPath =
                Path.GetFullPath(environment.WebRootPath);

            if (IsInsideDirectory(_rootPath, webRootPath))
            {
                throw new InvalidOperationException(
                    "El almacenamiento no puede ubicarse dentro de wwwroot.");
            }
        }

        _stagingPath = Path.Combine(_rootPath, ".staging");

        Directory.CreateDirectory(_rootPath);
        Directory.CreateDirectory(_stagingPath);
    }

    public async Task<StoredFileResult> StoreAsync(
        IFormFile file,
        string normalizedExtension,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(file);

        if (file.Length <= 0 ||
            file.Length >
                FileUploadConstraints.MaximumFileSizeBytes)
        {
            throw new InvalidDataException(
                "El tamaño del archivo no es válido.");
        }

        string extension =
            normalizedExtension.ToLowerInvariant();

        if (extension is not ".pdf" and
            not ".jpg" and
            not ".jpeg")
        {
            throw new InvalidDataException(
                "La extensión validada no está permitida.");
        }

        DateTimeOffset now = _timeProvider.GetUtcNow();

        string relativeDirectory = Path.Combine(
            now.Year.ToString(
                "D4",
                CultureInfo.InvariantCulture),
            now.Month.ToString(
                "D2",
                CultureInfo.InvariantCulture));

        string finalDirectory = Path.Combine(
            _rootPath,
            relativeDirectory);

        Directory.CreateDirectory(finalDirectory);

        string storedFileName =
            $"{Guid.NewGuid():N}{extension}";

        string finalPath = Path.Combine(
            finalDirectory,
            storedFileName);

        string temporaryPath = Path.Combine(
            _stagingPath,
            $"{Guid.NewGuid():N}.tmp");

        long totalBytes = 0;
        string sha256;

        try
        {
            await using Stream input = file.OpenReadStream();

            await using var output = new FileStream(
                temporaryPath,
                new FileStreamOptions
                {
                    Mode = FileMode.CreateNew,
                    Access = FileAccess.Write,
                    Share = FileShare.None,
                    BufferSize = _options.BufferSize,
                    Options =
                        FileOptions.Asynchronous |
                        FileOptions.SequentialScan
                });

            using IncrementalHash hash =
                IncrementalHash.CreateHash(
                    HashAlgorithmName.SHA256);

            byte[] buffer =
                ArrayPool<byte>.Shared.Rent(
                    _options.BufferSize);

            try
            {
                while (true)
                {
                    int bytesRead = await input.ReadAsync(
                        buffer.AsMemory(
                            0,
                            _options.BufferSize),
                        cancellationToken);

                    if (bytesRead == 0)
                    {
                        break;
                    }

                    totalBytes += bytesRead;

                    if (totalBytes >
                        FileUploadConstraints
                            .MaximumFileSizeBytes)
                    {
                        throw new InvalidDataException(
                            "El archivo excede el límite permitido.");
                    }

                    hash.AppendData(
                        buffer,
                        0,
                        bytesRead);

                    await output.WriteAsync(
                        buffer.AsMemory(0, bytesRead),
                        cancellationToken);
                }

                await output.FlushAsync(cancellationToken);

                sha256 = Convert.ToHexString(
                    hash.GetHashAndReset());
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(
                    buffer,
                    clearArray: true);
            }

            if (totalBytes != file.Length)
            {
                throw new InvalidDataException(
                    "La longitud copiada no coincide con la declarada.");
            }
        }
        catch
        {
            TryDeleteTemporaryFile(temporaryPath);
            throw;
        }

        try
        {
            File.Move(
                temporaryPath,
                finalPath,
                overwrite: false);
        }
        catch
        {
            TryDeleteTemporaryFile(temporaryPath);
            throw;
        }

        string storageKey = Path.Combine(
                relativeDirectory,
                storedFileName)
            .Replace('\\', '/');

        return new StoredFileResult(
            storageKey,
            storedFileName,
            totalBytes,
            sha256);
    }

    public Task DeleteIfExistsAsync(
        string storageKey,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        string filePath =
            ResolveStorageKey(storageKey);

        if (File.Exists(filePath))
        {
            File.Delete(filePath);
        }

        return Task.CompletedTask;
    }

    private string ResolveStorageKey(string storageKey)
    {
        if (string.IsNullOrWhiteSpace(storageKey) ||
            Path.IsPathRooted(storageKey))
        {
            throw new InvalidOperationException(
                "La clave de almacenamiento no es válida.");
        }

        string normalizedStorageKey =
            storageKey.Replace(
                '/',
                Path.DirectorySeparatorChar);

        string fullPath = Path.GetFullPath(
            Path.Combine(
                _rootPath,
                normalizedStorageKey));

        if (!IsInsideDirectory(fullPath, _rootPath))
        {
            throw new InvalidOperationException(
                "La clave intenta salir del almacenamiento.");
        }

        return fullPath;
    }

    private static bool IsInsideDirectory(
        string candidatePath,
        string parentPath)
    {
        string relativePath = Path.GetRelativePath(
            parentPath,
            candidatePath);

        return relativePath != ".." &&
               !relativePath.StartsWith(
                   $"..{Path.DirectorySeparatorChar}",
                   StringComparison.Ordinal) &&
               !Path.IsPathRooted(relativePath);
    }

    private void TryDeleteTemporaryFile(string temporaryPath)
    {
        try
        {
            if (File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }
        }
        catch (Exception exception)
            when (exception is IOException or
                  UnauthorizedAccessException)
        {
            _logger.LogWarning(
                exception,
                "No fue posible eliminar el archivo temporal.");
        }
    }
}