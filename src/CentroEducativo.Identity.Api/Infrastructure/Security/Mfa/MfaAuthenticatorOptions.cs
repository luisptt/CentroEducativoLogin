namespace CentroEducativo.Identity.Api.Infrastructure.Security.Mfa;

public sealed class MfaAuthenticatorOptions
{
    public const string SectionName = "Authenticator";

    public string Issuer { get; set; } =
        "Centro Educativo";
}