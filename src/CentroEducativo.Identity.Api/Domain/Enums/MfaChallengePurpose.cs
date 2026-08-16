namespace CentroEducativo.Identity.Api.Domain.Enums;

public enum MfaChallengePurpose : byte
{
    SetupAuthenticator = 1,
    VerifyAuthenticator = 2
}