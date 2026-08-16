using System.Text;
using CentroEducativo.Identity.Api.Infrastructure.Files;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace CentroEducativo.Identity.Api.Tests.Files;

public sealed class MagicNumberFileValidationServiceTests
{
    private readonly MagicNumberFileValidationService _validator =
        new();

    [Fact]
    public async Task ValidateAsync_WithValidPdf_ReturnsSuccess()
    {
        byte[] content = Encoding.ASCII.GetBytes(
            "%PDF-1.7\n1 0 obj\n<<>>\nendobj\n%%EOF\n");

        IFormFile file = CreateFile(
            content,
            "documento.pdf",
            "application/pdf");

        var result = await _validator.ValidateAsync(file);

        Assert.True(result.IsValid);
        Assert.Equal(".pdf", result.NormalizedExtension);
        Assert.Equal(
            "application/pdf",
            result.DetectedContentType);
    }

    [Fact]
    public async Task ValidateAsync_WithValidJpeg_ReturnsSuccess()
    {
        byte[] content =
        {
            0xFF, 0xD8, 0xFF, 0xE0,
            0x00, 0x10, 0x4A, 0x46,
            0x49, 0x46, 0x00,
            0xFF, 0xD9
        };

        IFormFile file = CreateFile(
            content,
            "fotografia.jpeg",
            "image/jpeg");

        var result = await _validator.ValidateAsync(file);

        Assert.True(result.IsValid);
        Assert.Equal(
            "image/jpeg",
            result.DetectedContentType);
    }

    [Fact]
    public async Task ValidateAsync_WithScriptRenamedAsPdf_ReturnsFailure()
    {
        byte[] content = Encoding.UTF8.GetBytes(
            "<script>alert('ataque')</script>");

        IFormFile file = CreateFile(
            content,
            "ataque.pdf",
            "application/pdf");

        var result = await _validator.ValidateAsync(file);

        Assert.False(result.IsValid);
        Assert.Equal(
            "FILE_SIGNATURE_INVALID",
            result.ErrorCode);
    }

    [Fact]
    public async Task ValidateAsync_WithMismatchedExtension_ReturnsFailure()
    {
        byte[] content =
        {
            0xFF, 0xD8, 0xFF,
            0x00,
            0xFF, 0xD9
        };

        IFormFile file = CreateFile(
            content,
            "imagen.pdf",
            "image/jpeg");

        var result = await _validator.ValidateAsync(file);

        Assert.False(result.IsValid);
        Assert.Equal(
            "FILE_TYPE_MISMATCH",
            result.ErrorCode);
    }

    [Fact]
    public async Task ValidateAsync_WithInvalidMime_ReturnsFailure()
    {
        byte[] content = Encoding.ASCII.GetBytes(
            "%PDF-1.7\n%%EOF");

        IFormFile file = CreateFile(
            content,
            "documento.pdf",
            "application/octet-stream");

        var result = await _validator.ValidateAsync(file);

        Assert.False(result.IsValid);
        Assert.Equal(
            "FILE_MIME_MISMATCH",
            result.ErrorCode);
    }

    [Fact]
    public async Task ValidateAsync_WithPdfWithoutEndMarker_ReturnsFailure()
    {
        byte[] content = Encoding.ASCII.GetBytes(
            "%PDF-1.7\ncontenido incompleto");

        IFormFile file = CreateFile(
            content,
            "incompleto.pdf",
            "application/pdf");

        var result = await _validator.ValidateAsync(file);

        Assert.False(result.IsValid);
        Assert.Equal(
            "FILE_STRUCTURE_INVALID",
            result.ErrorCode);
    }

    [Fact]
    public async Task ValidateAsync_WithOversizedFile_ReturnsFailure()
    {
        IFormFile file = new FormFile(
            Stream.Null,
            0,
            MagicNumberFileValidationService
                .MaximumFileSizeBytes + 1,
            "file",
            "grande.pdf")
        {
            Headers = new HeaderDictionary(),
            ContentType = "application/pdf"
        };

        var result = await _validator.ValidateAsync(file);

        Assert.False(result.IsValid);
        Assert.Equal(
            "FILE_TOO_LARGE",
            result.ErrorCode);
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
}