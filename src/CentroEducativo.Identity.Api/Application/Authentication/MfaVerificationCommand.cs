namespace CentroEducativo.Identity.Api.Application.Authentication;

public sealed record MfaVerificationCommand(
    string? ChallengeToken,
    string? Code);