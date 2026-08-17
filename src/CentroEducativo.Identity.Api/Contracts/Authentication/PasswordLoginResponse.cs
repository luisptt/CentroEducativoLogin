namespace CentroEducativo.Identity.Api.Contracts.Authentication;

public sealed record PasswordLoginResponse(
    string ChallengePurpose,
    string ChallengeToken,
    DateTimeOffset ChallengeExpiresAtUtc);