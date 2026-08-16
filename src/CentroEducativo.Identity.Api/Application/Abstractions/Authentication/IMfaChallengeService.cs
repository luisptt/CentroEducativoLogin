using CentroEducativo.Identity.Api.Application.Authentication;
using CentroEducativo.Identity.Api.Domain.Entities;
using CentroEducativo.Identity.Api.Domain.Enums;

namespace CentroEducativo.Identity.Api.Application.Abstractions.Authentication;

public interface IMfaChallengeService
{
    Task<IssuedMfaChallenge> IssueAsync(
        ApplicationUser user,
        MfaChallengePurpose purpose,
        CancellationToken cancellationToken = default);

    Task<MfaChallenge?> FindActiveAsync(
        string? challengeToken,
        MfaChallengePurpose expectedPurpose,
        CancellationToken cancellationToken = default);

    Task RegisterFailedAttemptAsync(
        MfaChallenge challenge,
        CancellationToken cancellationToken = default);

    Task ConsumeAsync(
        MfaChallenge challenge,
        CancellationToken cancellationToken = default);

    Task RevokeAsync(
        MfaChallenge challenge,
        CancellationToken cancellationToken = default);

    string HashChallengeToken(string challengeToken);
}