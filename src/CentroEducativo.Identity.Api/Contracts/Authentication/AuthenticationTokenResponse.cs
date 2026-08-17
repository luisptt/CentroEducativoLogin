namespace CentroEducativo.Identity.Api.Contracts.Authentication;

public sealed record AuthenticationTokenResponse(
    string TokenType,
    string AccessToken,
    DateTimeOffset AccessTokenExpiresAtUtc,
    string RefreshToken,
    DateTimeOffset RefreshTokenExpiresAtUtc);