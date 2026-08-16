namespace CentroEducativo.Identity.Api.Application.Files;

public sealed record StoredFileResult(
    string StorageKey,
    string StoredFileName,
    long SizeBytes,
    string Sha256);