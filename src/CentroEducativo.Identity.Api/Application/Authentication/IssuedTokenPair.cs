namespace CentroEducativo.Identity.Api.Application.Authentication;

public sealed record IssuedTokenPair(
    string AccessToken,
    DateTimeOffset AccessTokenExpiresAtUtc,
    string RefreshToken,
    Guid RefreshTokenId,
    DateTimeOffset RefreshTokenExpiresAtUtc);