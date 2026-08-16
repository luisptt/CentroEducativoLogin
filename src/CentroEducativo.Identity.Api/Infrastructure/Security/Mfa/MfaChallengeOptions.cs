namespace CentroEducativo.Identity.Api.Infrastructure.Security.Mfa;

public sealed class MfaChallengeOptions
{
    public const string SectionName = "MfaChallenge";

    public int LifetimeMinutes { get; set; } = 5;
}