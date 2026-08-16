using Microsoft.AspNetCore.Identity;

namespace CentroEducativo.Identity.Api.Domain.Entities;

public sealed class ApplicationUser : IdentityUser<Guid>
{
    public string Nombres { get; set; } = string.Empty;

    public string Apellidos { get; set; } = string.Empty;

    public bool Activo { get; set; } = true;

    public DateTimeOffset CreadoEnUtc { get; set; } =
        DateTimeOffset.UtcNow;

    public DateTimeOffset? ActualizadoEnUtc { get; set; }

    public ICollection<UserDocument> Documents { get; set; } =
        new List<UserDocument>();

    public ICollection<RefreshToken> RefreshTokens { get; set; } =
        new List<RefreshToken>();

    public ICollection<MfaChallenge> MfaChallenges { get; set; } =
        new List<MfaChallenge>();
}