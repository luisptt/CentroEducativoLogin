using System.Text;
using CentroEducativo.Identity.Api.Application.Abstractions.Files;
using CentroEducativo.Identity.Api.Application.Files;
using Microsoft.AspNetCore.Http;

namespace CentroEducativo.Identity.Api.Infrastructure.Files;

public sealed class MagicNumberFileValidationService
    : IFileValidationService
{
    public const long MaximumFileSizeBytes =
        FileUploadConstraints.MaximumFileSizeBytes;

    private const int PdfTailInspectionSize = 2048;

    private static readonly byte[] PdfHeader =
    {
        0x25, 0x50, 0x44, 0x46, 0x2D
    };

    private static readonly byte[] PdfEndMarker =
        Encoding.ASCII.GetBytes("%%EOF");

    private static readonly byte[] JpegHeader =
    {
        0xFF, 0xD8, 0xFF
    };

    private static readonly byte[] JpegEndMarker =
    {
        0xFF, 0xD9
    };

    public async Task<FileValidationResult> ValidateAsync(
        IFormFile? file,
        CancellationToken cancellationToken = default)
    {
        if (file is null)
        {
            return FileValidationResult.Failure(
                "FILE_REQUIRED",
                "Debe proporcionar un documento.");
        }

        if (file.Length <= 0)
        {
            return FileValidationResult.Failure(
                "FILE_EMPTY",
                "El documento está vacío.");
        }

        if (file.Length > MaximumFileSizeBytes)
        {
            return FileValidationResult.Failure(
                "FILE_TOO_LARGE",
                "El documento excede el límite de 10 MiB.");
        }

        string fileName = ExtractFileName(file.FileName);

        if (string.IsNullOrWhiteSpace(fileName) ||
            fileName.Length > 255)
        {
            return FileValidationResult.Failure(
                "FILE_NAME_INVALID",
                "El nombre del documento no es válido.");
        }

        string extension =
            Path.GetExtension(fileName).ToLowerInvariant();

        if (extension is not ".pdf" and
            not ".jpg" and
            not ".jpeg")
        {
            return FileValidationResult.Failure(
                "FILE_EXTENSION_NOT_ALLOWED",
                "Solo se permiten documentos PDF o JPEG.");
        }

        try
        {
            await using Stream stream = file.OpenReadStream();

            if (!stream.CanRead || !stream.CanSeek)
            {
                return FileValidationResult.Failure(
                    "FILE_STREAM_INVALID",
                    "No fue posible inspeccionar el documento.");
            }

            byte[] header = new byte[PdfHeader.Length];

            int headerBytesRead = await ReadUpToAsync(
                stream,
                header,
                cancellationToken);

            bool isPdf =
                headerBytesRead >= PdfHeader.Length &&
                header.AsSpan(0, headerBytesRead)
                    .StartsWith(PdfHeader);

            bool isJpeg =
                headerBytesRead >= JpegHeader.Length &&
                header.AsSpan(0, headerBytesRead)
                    .StartsWith(JpegHeader);

            if (!isPdf && !isJpeg)
            {
                return FileValidationResult.Failure(
                    "FILE_SIGNATURE_INVALID",
                    "La firma binaria del documento no es válida.");
            }

            string detectedContentType =
                isPdf ? "application/pdf" : "image/jpeg";

            bool extensionMatches =
                isPdf
                    ? extension == ".pdf"
                    : extension is ".jpg" or ".jpeg";

            if (!extensionMatches)
            {
                return FileValidationResult.Failure(
                    "FILE_TYPE_MISMATCH",
                    "La extensión no coincide con el contenido.");
            }

            if (!string.Equals(
                    file.ContentType,
                    detectedContentType,
                    StringComparison.OrdinalIgnoreCase))
            {
                return FileValidationResult.Failure(
                    "FILE_MIME_MISMATCH",
                    "El tipo MIME no coincide con el contenido.");
            }

            bool hasValidStructure = isPdf
                ? await HasPdfEndMarkerAsync(
                    stream,
                    cancellationToken)
                : await HasJpegEndMarkerAsync(
                    stream,
                    cancellationToken);

            if (!hasValidStructure)
            {
                return FileValidationResult.Failure(
                    "FILE_STRUCTURE_INVALID",
                    "La estructura del documento está incompleta.");
            }

            return FileValidationResult.Success(
                extension,
                detectedContentType);
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (IOException)
        {
            return FileValidationResult.Failure(
                "FILE_READ_ERROR",
                "No fue posible leer el documento.");
        }
        catch (NotSupportedException)
        {
            return FileValidationResult.Failure(
                "FILE_READ_ERROR",
                "No fue posible leer el documento.");
        }
    }

    private static string ExtractFileName(string fileName)
    {
        string normalized =
            (fileName ?? string.Empty).Replace('\\', '/');

        int separatorPosition = normalized.LastIndexOf('/');

        return separatorPosition >= 0
            ? normalized[(separatorPosition + 1)..]
            : normalized;
    }

    private static async Task<bool> HasPdfEndMarkerAsync(
        Stream stream,
        CancellationToken cancellationToken)
    {
        int tailLength = (int)Math.Min(
            PdfTailInspectionSize,
            stream.Length);

        stream.Seek(-tailLength, SeekOrigin.End);

        byte[] tail = new byte[tailLength];

        int bytesRead = await ReadUpToAsync(
            stream,
            tail,
            cancellationToken);

        return tail.AsSpan(0, bytesRead)
            .IndexOf(PdfEndMarker) >= 0;
    }

    private static async Task<bool> HasJpegEndMarkerAsync(
        Stream stream,
        CancellationToken cancellationToken)
    {
        if (stream.Length < JpegEndMarker.Length)
        {
            return false;
        }

        stream.Seek(
            -JpegEndMarker.Length,
            SeekOrigin.End);

        byte[] endMarker =
            new byte[JpegEndMarker.Length];

        int bytesRead = await ReadUpToAsync(
            stream,
            endMarker,
            cancellationToken);

        return bytesRead == JpegEndMarker.Length &&
               endMarker.AsSpan().SequenceEqual(JpegEndMarker);
    }

    private static async Task<int> ReadUpToAsync(
        Stream stream,
        Memory<byte> buffer,
        CancellationToken cancellationToken)
    {
        int totalBytesRead = 0;

        while (totalBytesRead < buffer.Length)
        {
            int bytesRead = await stream.ReadAsync(
                buffer[totalBytesRead..],
                cancellationToken);

            if (bytesRead == 0)
            {
                break;
            }

            totalBytesRead += bytesRead;
        }

        return totalBytesRead;
    }
}