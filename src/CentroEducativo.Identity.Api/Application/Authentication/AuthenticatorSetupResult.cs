namespace CentroEducativo.Identity.Api.Application.Authentication;

public sealed record AuthenticatorSetupResult(
    bool Succeeded,
    string? SharedKey,
    string? AuthenticatorUri,
    DateTimeOffset? ChallengeExpiresAtUtc,
    IReadOnlyCollection<AuthenticationError> Errors)
{
    public static AuthenticatorSetupResult Success(
        string sharedKey,
        string authenticatorUri,
        DateTimeOffset challengeExpiresAtUtc)
    {
        if (string.IsNullOrWhiteSpace(sharedKey))
        {
            throw new ArgumentException(
                "La clave Authenticator es obligatoria.",
                nameof(sharedKey));
        }

        if (string.IsNullOrWhiteSpace(
                authenticatorUri))
        {
            throw new ArgumentException(
                "El URI Authenticator es obligatorio.",
                nameof(authenticatorUri));
        }

        return new AuthenticatorSetupResult(
            Succeeded: true,
            SharedKey: sharedKey,
            AuthenticatorUri: authenticatorUri,
            ChallengeExpiresAtUtc:
                challengeExpiresAtUtc,
            Errors:
                Array.Empty<AuthenticationError>());
    }

    public static AuthenticatorSetupResult Failure(
        params AuthenticationError[] errors)
    {
        ArgumentNullException.ThrowIfNull(errors);

        if (errors.Length == 0)
        {
            throw new ArgumentException(
                "Debe proporcionarse al menos un error.",
                nameof(errors));
        }

        return new AuthenticatorSetupResult(
            Succeeded: false,
            SharedKey: null,
            AuthenticatorUri: null,
            ChallengeExpiresAtUtc: null,
            Errors:
                Array.AsReadOnly(
                    errors.ToArray()));
    }
}