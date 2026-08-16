using System.Security.Cryptography;
using System.Text;
using CentroEducativo.Identity.Api.Application.Files;
using CentroEducativo.Identity.Api.Infrastructure.Files;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace CentroEducativo.Identity.Api.Tests.Files;

public sealed class LocalFileStorageServiceTests
{
    [Fact]
    public async Task StoreAsync_WithValidFile_StoresAndHashesContent()
    {
        string temporaryDirectory = CreateTemporaryDirectory();

        try
        {
            TestWebHostEnvironment environment =
                CreateEnvironment(temporaryDirectory);

            string storageRoot = Path.Combine(
                temporaryDirectory,
                "documents");

            LocalFileStorageService service =
                CreateService(environment, storageRoot);

            byte[] content = Encoding.ASCII.GetBytes(
                "%PDF-1.7\ncontenido de prueba\n%%EOF");

            IFormFile file = CreateFile(
                content,
                "documento-original.pdf",
                "application/pdf");

            StoredFileResult result = await service.StoreAsync(
                file,
                ".pdf");

            string storedPath = Path.Combine(
                storageRoot,
                result.StorageKey.Replace(
                    '/',
                    Path.DirectorySeparatorChar));

            Assert.True(File.Exists(storedPath));
            Assert.Equal(content, await File.ReadAllBytesAsync(storedPath));
            Assert.Equal(content.LongLength, result.SizeBytes);

            Assert.Equal(
                Convert.ToHexString(SHA256.HashData(content)),
                result.Sha256);

            Assert.EndsWith(".pdf", result.StoredFileName);

            Assert.False(
                result.StoredFileName.Contains(
                    "documento-original",
                    StringComparison.OrdinalIgnoreCase));

            Assert.False(
                Path.IsPathRooted(result.StorageKey));
        }
        finally
        {
            DeleteTemporaryDirectory(temporaryDirectory);
        }
    }

    [Fact]
    public async Task DeleteIfExistsAsync_WithStoredFile_RemovesFile()
    {
        string temporaryDirectory = CreateTemporaryDirectory();

        try
        {
            TestWebHostEnvironment environment =
                CreateEnvironment(temporaryDirectory);

            string storageRoot = Path.Combine(
                temporaryDirectory,
                "documents");

            LocalFileStorageService service =
                CreateService(environment, storageRoot);

            byte[] content = Encoding.ASCII.GetBytes(
                "%PDF-1.7\n%%EOF");

            StoredFileResult result = await service.StoreAsync(
                CreateFile(
                    content,
                    "documento.pdf",
                    "application/pdf"),
                ".pdf");

            string storedPath = Path.Combine(
                storageRoot,
                result.StorageKey.Replace(
                    '/',
                    Path.DirectorySeparatorChar));

            Assert.True(File.Exists(storedPath));

            await service.DeleteIfExistsAsync(
                result.StorageKey);

            Assert.False(File.Exists(storedPath));
        }
        finally
        {
            DeleteTemporaryDirectory(temporaryDirectory);
        }
    }

    [Fact]
    public async Task DeleteIfExistsAsync_WithTraversalPath_Throws()
    {
        string temporaryDirectory = CreateTemporaryDirectory();

        try
        {
            TestWebHostEnvironment environment =
                CreateEnvironment(temporaryDirectory);

            LocalFileStorageService service =
                CreateService(
                    environment,
                    Path.Combine(
                        temporaryDirectory,
                        "documents"));

            await Assert.ThrowsAsync<InvalidOperationException>(
                () => service.DeleteIfExistsAsync(
                    "../archivo-externo.pdf"));
        }
        finally
        {
            DeleteTemporaryDirectory(temporaryDirectory);
        }
    }

    [Fact]
    public async Task StoreAsync_WithOversizedFile_Throws()
    {
        string temporaryDirectory = CreateTemporaryDirectory();

        try
        {
            TestWebHostEnvironment environment =
                CreateEnvironment(temporaryDirectory);

            LocalFileStorageService service =
                CreateService(
                    environment,
                    Path.Combine(
                        temporaryDirectory,
                        "documents"));

            IFormFile oversizedFile = new FormFile(
                Stream.Null,
                0,
                FileUploadConstraints.MaximumFileSizeBytes + 1,
                "file",
                "grande.pdf")
            {
                Headers = new HeaderDictionary(),
                ContentType = "application/pdf"
            };

            await Assert.ThrowsAsync<InvalidDataException>(
                () => service.StoreAsync(
                    oversizedFile,
                    ".pdf"));
        }
        finally
        {
            DeleteTemporaryDirectory(temporaryDirectory);
        }
    }

    [Fact]
    public void Constructor_WithStorageInsideWebRoot_Throws()
    {
        string temporaryDirectory = CreateTemporaryDirectory();

        try
        {
            TestWebHostEnvironment environment =
                CreateEnvironment(temporaryDirectory);

            string unsafeStorageRoot = Path.Combine(
                environment.WebRootPath,
                "uploads");

            Assert.Throws<InvalidOperationException>(
                () => CreateService(
                    environment,
                    unsafeStorageRoot));
        }
        finally
        {
            DeleteTemporaryDirectory(temporaryDirectory);
        }
    }

    private static LocalFileStorageService CreateService(
        IWebHostEnvironment environment,
        string storageRoot)
    {
        return new LocalFileStorageService(
            Options.Create(
                new FileStorageOptions
                {
                    RootPath = storageRoot,
                    BufferSize = 4096
                }),
            environment,
            TimeProvider.System,
            NullLogger<LocalFileStorageService>.Instance);
    }

    private static TestWebHostEnvironment CreateEnvironment(
        string temporaryDirectory)
    {
        string contentRoot = Path.Combine(
            temporaryDirectory,
            "content");

        string webRoot = Path.Combine(
            contentRoot,
            "wwwroot");

        Directory.CreateDirectory(webRoot);

        return new TestWebHostEnvironment
        {
            ContentRootPath = contentRoot,
            WebRootPath = webRoot
        };
    }

    private static IFormFile CreateFile(
        byte[] content,
        string fileName,
        string contentType)
    {
        var stream = new MemoryStream(content);

        return new FormFile(
            stream,
            0,
            stream.Length,
            "file",
            fileName)
        {
            Headers = new HeaderDictionary(),
            ContentType = contentType
        };
    }

    private static string CreateTemporaryDirectory()
    {
        string directory = Path.Combine(
            Path.GetTempPath(),
            $"centro-educativo-tests-{Guid.NewGuid():N}");

        Directory.CreateDirectory(directory);

        return directory;
    }

    private static void DeleteTemporaryDirectory(string directory)
    {
        if (Directory.Exists(directory))
        {
            Directory.Delete(
                directory,
                recursive: true);
        }
    }

    private sealed class TestWebHostEnvironment
        : IWebHostEnvironment
    {
        public string ApplicationName { get; set; } =
            "CentroEducativo.Identity.Api.Tests";

        public IFileProvider WebRootFileProvider { get; set; } =
            new NullFileProvider();

        public string WebRootPath { get; set; } =
            string.Empty;

        public string EnvironmentName { get; set; } =
            Environments.Development;

        public string ContentRootPath { get; set; } =
            string.Empty;

        public IFileProvider ContentRootFileProvider { get; set; } =
            new NullFileProvider();
    }
}
