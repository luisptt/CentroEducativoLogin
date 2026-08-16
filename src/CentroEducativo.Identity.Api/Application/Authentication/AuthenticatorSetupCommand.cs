namespace CentroEducativo.Identity.Api.Application.Authentication;

public sealed record AuthenticatorSetupCommand(
    string? ChallengeToken);