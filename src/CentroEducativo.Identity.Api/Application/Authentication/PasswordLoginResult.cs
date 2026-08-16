using CentroEducativo.Identity.Api.Domain.Enums;

namespace CentroEducativo.Identity.Api.Application.Authentication;

public sealed record PasswordLoginResult(
    bool CredentialsAccepted,
    MfaChallengePurpose? ChallengePurpose,
    string? ChallengeToken,
    DateTimeOffset? ChallengeExpiresAtUtc,
    IReadOnlyCollection<AuthenticationError> Errors)
{
    public static PasswordLoginResult Challenge(
        IssuedMfaChallenge issuedChallenge)
    {
        ArgumentNullException.ThrowIfNull(
            issuedChallenge);

        if (issuedChallenge.ChallengeId == Guid.Empty
            || string.IsNullOrWhiteSpace(
                issuedChallenge.ChallengeToken))
        {
            throw new ArgumentException(
                "El desafío MFA emitido no es válido.",
                nameof(issuedChallenge));
        }

        return new PasswordLoginResult(
            CredentialsAccepted: true,
            ChallengePurpose:
                issuedChallenge.Purpose,
            ChallengeToken:
                issuedChallenge.ChallengeToken,
            ChallengeExpiresAtUtc:
                issuedChallenge.ExpiresAtUtc,
            Errors:
                Array.Empty<AuthenticationError>());
    }

    public static PasswordLoginResult Failure(
        params AuthenticationError[] errors)
    {
        ArgumentNullException.ThrowIfNull(errors);

        if (errors.Length == 0)
        {
            throw new ArgumentException(
                "Debe proporcionarse al menos un error.",
                nameof(errors));
        }

        return new PasswordLoginResult(
            CredentialsAccepted: false,
            ChallengePurpose: null,
            ChallengeToken: null,
            ChallengeExpiresAtUtc: null,
            Errors:
                Array.AsReadOnly(
                    errors.ToArray()));
    }
}