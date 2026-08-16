namespace CentroEducativo.Identity.Api.Application.Files;

public sealed record FileValidationResult(
    bool IsValid,
    string? ErrorCode,
    string? ErrorMessage,
    string? NormalizedExtension,
    string? DetectedContentType)
{
    public static FileValidationResult Success(
        string extension,
        string contentType)
    {
        return new FileValidationResult(
            true,
            null,
            null,
            extension,
            contentType);
    }

    public static FileValidationResult Failure(
        string errorCode,
        string errorMessage)
    {
        return new FileValidationResult(
            false,
            errorCode,
            errorMessage,
            null,
            null);
    }
}