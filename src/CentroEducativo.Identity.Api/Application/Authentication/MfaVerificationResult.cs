namespace CentroEducativo.Identity.Api.Application.Authentication;

public sealed record MfaVerificationResult(
    bool Succeeded,
    string? AccessToken,
    DateTimeOffset? AccessTokenExpiresAtUtc,
    string? RefreshToken,
    DateTimeOffset? RefreshTokenExpiresAtUtc,
    IReadOnlyCollection<AuthenticationError> Errors)
{
    public static MfaVerificationResult Success(
        IssuedTokenPair issuedTokens)
    {
        ArgumentNullException.ThrowIfNull(
            issuedTokens);

        if (string.IsNullOrWhiteSpace(
                issuedTokens.AccessToken)
            || string.IsNullOrWhiteSpace(
                issuedTokens.RefreshToken))
        {
            throw new ArgumentException(
                "Los tokens emitidos no son válidos.",
                nameof(issuedTokens));
        }

        return new MfaVerificationResult(
            Succeeded: true,
            AccessToken:
                issuedTokens.AccessToken,
            AccessTokenExpiresAtUtc:
                issuedTokens.AccessTokenExpiresAtUtc,
            RefreshToken:
                issuedTokens.RefreshToken,
            RefreshTokenExpiresAtUtc:
                issuedTokens.RefreshTokenExpiresAtUtc,
            Errors:
                Array.Empty<AuthenticationError>());
    }

    public static MfaVerificationResult Failure(
        params AuthenticationError[] errors)
    {
        ArgumentNullException.ThrowIfNull(errors);

        if (errors.Length == 0)
        {
            throw new ArgumentException(
                "Debe proporcionarse al menos un error.",
                nameof(errors));
        }

        return new MfaVerificationResult(
            Succeeded: false,
            AccessToken: null,
            AccessTokenExpiresAtUtc: null,
            RefreshToken: null,
            RefreshTokenExpiresAtUtc: null,
            Errors:
                Array.AsReadOnly(
                    errors.ToArray()));
    }
}