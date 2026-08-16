using CentroEducativo.Identity.Api.Domain.Enums;

namespace CentroEducativo.Identity.Api.Application.Authentication;

public sealed record IssuedMfaChallenge(
    Guid ChallengeId,
    string ChallengeToken,
    MfaChallengePurpose Purpose,
    DateTimeOffset ExpiresAtUtc);