namespace CentroEducativo.Identity.Api.Contracts.Authentication;

public sealed record AuthenticatorSetupResponse(
    string SharedKey,
    string AuthenticatorUri,
    DateTimeOffset ChallengeExpiresAtUtc);