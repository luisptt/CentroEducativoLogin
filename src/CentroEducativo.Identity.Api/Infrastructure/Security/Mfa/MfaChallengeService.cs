using System.Security.Cryptography;
using System.Text;
using CentroEducativo.Identity.Api.Application.Abstractions.Authentication;
using CentroEducativo.Identity.Api.Application.Authentication;
using CentroEducativo.Identity.Api.Domain.Entities;
using CentroEducativo.Identity.Api.Domain.Enums;
using CentroEducativo.Identity.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CentroEducativo.Identity.Api.Infrastructure.Security.Mfa;

public sealed class MfaChallengeService
    : IMfaChallengeService
{
    private const int ChallengeTokenSizeBytes = 64;
    private const int MaximumChallengeTokenLength = 512;

    private readonly ApplicationDbContext _dbContext;
    private readonly MfaChallengeOptions _options;
    private readonly TimeProvider _timeProvider;

    public MfaChallengeService(
        ApplicationDbContext dbContext,
        IOptions<MfaChallengeOptions> options,
        TimeProvider timeProvider)
    {
        _dbContext = dbContext;
        _options = options.Value;
        _timeProvider = timeProvider;
    }

    public async Task<IssuedMfaChallenge> IssueAsync(
        ApplicationUser user,
        MfaChallengePurpose purpose,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);

        if (user.Id == Guid.Empty)
        {
            throw new ArgumentException(
                "El usuario debe tener un identificador.",
                nameof(user));
        }

        if (!user.Activo)
        {
            throw new InvalidOperationException(
                "No se puede emitir un desafío "
                + "para un usuario inactivo.");
        }

        if (!Enum.IsDefined(
                typeof(MfaChallengePurpose),
                purpose))
        {
            throw new ArgumentOutOfRangeException(
                nameof(purpose),
                "El propósito MFA no es válido.");
        }

        cancellationToken.ThrowIfCancellationRequested();

        var now = _timeProvider.GetUtcNow();

        var activeChallenges =
            await _dbContext.MfaChallenges
                .Where(
                    challenge =>
                        challenge.UserId == user.Id
                        && challenge.ConsumedAtUtc == null
                        && challenge.RevokedAtUtc == null)
                .ToListAsync(cancellationToken);

        foreach (var activeChallenge in activeChallenges)
        {
            activeChallenge.RevokedAtUtc =
                GetValidTransitionTime(
                    activeChallenge,
                    now);
        }

        if (activeChallenges.Count > 0)
        {
            await _dbContext.SaveChangesAsync(
                cancellationToken);
        }

        var challengeToken =
            GenerateChallengeToken();

        var challenge = new MfaChallenge
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            TokenHash =
                HashChallengeToken(challengeToken),
            Purpose = purpose,
            CreatedAtUtc = now,
            ExpiresAtUtc =
                now.AddMinutes(
                    _options.LifetimeMinutes),
            FailedAttempts = 0
        };

        _dbContext.MfaChallenges.Add(challenge);

        await _dbContext.SaveChangesAsync(
            cancellationToken);

        return new IssuedMfaChallenge(
            ChallengeId: challenge.Id,
            ChallengeToken: challengeToken,
            Purpose: challenge.Purpose,
            ExpiresAtUtc: challenge.ExpiresAtUtc);
    }

    public async Task<MfaChallenge?> FindActiveAsync(
        string? challengeToken,
        MfaChallengePurpose expectedPurpose,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(challengeToken)
            || challengeToken.Length
                > MaximumChallengeTokenLength)
        {
            return null;
        }

        if (!Enum.IsDefined(
                typeof(MfaChallengePurpose),
                expectedPurpose))
        {
            return null;
        }

        var tokenHash =
            HashChallengeToken(challengeToken);

        var now = _timeProvider.GetUtcNow();

        return await _dbContext.MfaChallenges
            .SingleOrDefaultAsync(
                challenge =>
                    challenge.TokenHash == tokenHash
                    && challenge.Purpose
                        == expectedPurpose
                    && challenge.ConsumedAtUtc == null
                    && challenge.RevokedAtUtc == null
                    && challenge.ExpiresAtUtc > now,
                cancellationToken);
    }

    public async Task RegisterFailedAttemptAsync(
        MfaChallenge challenge,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(challenge);

        EnsureChallengeCanBeUsed(challenge);

        checked
        {
            challenge.FailedAttempts++;
        }

        await _dbContext.SaveChangesAsync(
            cancellationToken);
    }

    public async Task ConsumeAsync(
        MfaChallenge challenge,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(challenge);

        EnsureChallengeCanBeUsed(challenge);

        challenge.ConsumedAtUtc =
            GetValidTransitionTime(
                challenge,
                _timeProvider.GetUtcNow());

        await _dbContext.SaveChangesAsync(
            cancellationToken);
    }

    public async Task RevokeAsync(
        MfaChallenge challenge,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(challenge);

        if (challenge.ConsumedAtUtc is not null)
        {
            throw new InvalidOperationException(
                "Un desafío consumido no puede revocarse.");
        }

        if (challenge.RevokedAtUtc is not null)
        {
            return;
        }

        challenge.RevokedAtUtc =
            GetValidTransitionTime(
                challenge,
                _timeProvider.GetUtcNow());

        await _dbContext.SaveChangesAsync(
            cancellationToken);
    }

    public string HashChallengeToken(
        string challengeToken)
    {
        if (string.IsNullOrWhiteSpace(challengeToken))
        {
            throw new ArgumentException(
                "El token del desafío es obligatorio.",
                nameof(challengeToken));
        }

        if (challengeToken.Length
            > MaximumChallengeTokenLength)
        {
            throw new ArgumentException(
                "El token del desafío supera "
                + "la longitud permitida.",
                nameof(challengeToken));
        }

        var tokenBytes =
            Encoding.UTF8.GetBytes(challengeToken);

        var hashBytes =
            SHA256.HashData(tokenBytes);

        try
        {
            return Convert.ToHexString(hashBytes);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(
                tokenBytes);

            CryptographicOperations.ZeroMemory(
                hashBytes);
        }
    }

    private void EnsureChallengeCanBeUsed(
        MfaChallenge challenge)
    {
        if (challenge.ConsumedAtUtc is not null
            || challenge.RevokedAtUtc is not null
            || challenge.ExpiresAtUtc
                <= _timeProvider.GetUtcNow())
        {
            throw new InvalidOperationException(
                "El desafío MFA ya no está activo.");
        }
    }

    private static DateTimeOffset
        GetValidTransitionTime(
            MfaChallenge challenge,
            DateTimeOffset transitionTime)
    {
        return transitionTime < challenge.CreatedAtUtc
            ? challenge.CreatedAtUtc
            : transitionTime;
    }

    private static string GenerateChallengeToken()
    {
        var randomBytes =
            RandomNumberGenerator.GetBytes(
                ChallengeTokenSizeBytes);

        try
        {
            return Convert.ToBase64String(randomBytes)
                .TrimEnd('=')
                .Replace('+', '-')
                .Replace('/', '_');
        }
        finally
        {
            CryptographicOperations.ZeroMemory(
                randomBytes);
        }
    }
}