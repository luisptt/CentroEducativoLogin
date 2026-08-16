using CentroEducativo.Identity.Api.Domain.Enums;

namespace CentroEducativo.Identity.Api.Domain.Entities;

public sealed class MfaChallenge
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }

    public string TokenHash { get; set; } = string.Empty;

    public MfaChallengePurpose Purpose { get; set; }

    public DateTimeOffset CreatedAtUtc { get; set; }

    public DateTimeOffset ExpiresAtUtc { get; set; }

    public DateTimeOffset? ConsumedAtUtc { get; set; }

    public DateTimeOffset? RevokedAtUtc { get; set; }

    public int FailedAttempts { get; set; }

    public byte[] RowVersion { get; set; } =
        Array.Empty<byte>();

    public ApplicationUser User { get; set; } = null!;
}