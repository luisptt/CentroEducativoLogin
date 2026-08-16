namespace CentroEducativo.Identity.Api.Domain.Entities;

public sealed class UserDocument
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }

    public string OriginalFileName { get; set; } = string.Empty;

    public string StoredFileName { get; set; } = string.Empty;

    public string StorageKey { get; set; } = string.Empty;

    public string ContentType { get; set; } = string.Empty;

    public string Extension { get; set; } = string.Empty;

    public long SizeBytes { get; set; }

    public string Sha256 { get; set; } = string.Empty;

    public DateTimeOffset CreatedAtUtc { get; set; } =
        DateTimeOffset.UtcNow;

    public bool IsActive { get; set; } = true;

    public ApplicationUser User { get; set; } = null!;
}