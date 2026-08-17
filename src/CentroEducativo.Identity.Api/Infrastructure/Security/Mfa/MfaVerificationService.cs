using CentroEducativo.Identity.Api.Application.Abstractions.Auditing;
using CentroEducativo.Identity.Api.Application.Abstractions.Authentication;
using CentroEducativo.Identity.Api.Application.Auditing;
using CentroEducativo.Identity.Api.Application.Authentication;
using CentroEducativo.Identity.Api.Domain.Entities;
using CentroEducativo.Identity.Api.Domain.Enums;
using CentroEducativo.Identity.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Options;

namespace CentroEducativo.Identity.Api.Infrastructure.Security.Mfa;

public sealed class MfaVerificationService
    : IMfaVerificationService
{
    private const int MaximumChallengeTokenLength = 512;
    private const int MaximumCodeLength = 32;

    private static readonly AuthenticationError
        InvalidRequestError =
            new(
                "Mfa.InvalidRequest",
                "Los datos de verificación MFA "
                + "no son válidos.");

    private static readonly AuthenticationError
        InvalidCodeOrChallengeError =
            new(
                "Mfa.InvalidCodeOrChallenge",
                "El código o desafío MFA no es válido "
                + "o ha expirado.");

    private readonly UserManager<ApplicationUser> _userManager;
    private readonly ApplicationDbContext _dbContext;
    private readonly IMfaChallengeService _mfaChallengeService;
    private readonly IAuthenticationTokenService _tokenService;
    private readonly IAuditOutboxService _auditOutboxService;
    private readonly IdentityOptions _identityOptions;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<MfaVerificationService> _logger;

    public MfaVerificationService(
        UserManager<ApplicationUser> userManager,
        ApplicationDbContext dbContext,
        IMfaChallengeService mfaChallengeService,
        IAuthenticationTokenService tokenService,
        IAuditOutboxService auditOutboxService,
        IOptions<IdentityOptions> identityOptions,
        TimeProvider timeProvider,
        ILogger<MfaVerificationService> logger)
    {
        _userManager = userManager;
        _dbContext = dbContext;
        _mfaChallengeService = mfaChallengeService;
        _tokenService = tokenService;
        _auditOutboxService = auditOutboxService;
        _identityOptions = identityOptions.Value;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task<MfaVerificationResult> VerifyAsync(
        MfaVerificationCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (!TryNormalize(
                command,
                out var normalizedCode))
        {
            return MfaVerificationResult.Failure(
                InvalidRequestError);
        }

        var executionStrategy =
            _dbContext.Database.CreateExecutionStrategy();

        return await executionStrategy.ExecuteAsync(
            async () =>
            {
                cancellationToken.ThrowIfCancellationRequested();

                await using var transaction =
                    await _dbContext.Database
                        .BeginTransactionAsync(
                            cancellationToken);

                Guid? userId = null;

                try
                {
                    var challenge =
                        await FindActiveChallengeAsync(
                            command.ChallengeToken!,
                            cancellationToken);

                    userId = challenge?.UserId;

                    if (challenge is null)
                    {
                        return await CommitFailureAsync(
                            transaction,
                            challenge: null,
                            user: null,
                            reason:
                                "InvalidOrExpiredChallenge",
                            lockedOut: false,
                            cancellationToken);
                    }

                    if (challenge.ExpiresAtUtc
                        <= _timeProvider.GetUtcNow())
                    {
                        await _mfaChallengeService
                            .RevokeAsync(
                                challenge,
                                cancellationToken);

                        return await CommitFailureAsync(
                            transaction,
                            challenge,
                            user: null,
                            reason: "ExpiredChallenge",
                            lockedOut: false,
                            cancellationToken);
                    }

                    var user =
                        await _userManager.FindByIdAsync(
                            challenge.UserId.ToString());

                    cancellationToken
                        .ThrowIfCancellationRequested();

                    if (user is null)
                    {
                        await _mfaChallengeService
                            .RevokeAsync(
                                challenge,
                                cancellationToken);

                        return await CommitFailureAsync(
                            transaction,
                            challenge,
                            user: null,
                            reason: "UserNotFound",
                            lockedOut: false,
                            cancellationToken);
                    }

                    if (!user.Activo)
                    {
                        await _mfaChallengeService
                            .RevokeAsync(
                                challenge,
                                cancellationToken);

                        return await CommitFailureAsync(
                            transaction,
                            challenge,
                            user,
                            reason: "InactiveUser",
                            lockedOut: false,
                            cancellationToken);
                    }

                    var isLockedOut =
                        await _userManager
                            .IsLockedOutAsync(user);

                    if (isLockedOut)
                    {
                        await _mfaChallengeService
                            .RevokeAsync(
                                challenge,
                                cancellationToken);

                        return await CommitFailureAsync(
                            transaction,
                            challenge,
                            user,
                            reason: "LockedOut",
                            lockedOut: true,
                            cancellationToken);
                    }

                    if (!IsPurposeConsistent(
                            challenge,
                            user))
                    {
                        await _mfaChallengeService
                            .RevokeAsync(
                                challenge,
                                cancellationToken);

                        return await CommitFailureAsync(
                            transaction,
                            challenge,
                            user,
                            reason:
                                "InconsistentMfaState",
                            lockedOut: false,
                            cancellationToken);
                    }

                    var authenticatorKey =
                        await _userManager
                            .GetAuthenticatorKeyAsync(
                                user);

                    if (string.IsNullOrWhiteSpace(
                            authenticatorKey))
                    {
                        await _mfaChallengeService
                            .RevokeAsync(
                                challenge,
                                cancellationToken);

                        return await CommitFailureAsync(
                            transaction,
                            challenge,
                            user,
                            reason:
                                "AuthenticatorNotConfigured",
                            lockedOut: false,
                            cancellationToken);
                    }

                    var roles =
                        await _userManager
                            .GetRolesAsync(user);

                    if (roles.Count == 0)
                    {
                        await _mfaChallengeService
                            .RevokeAsync(
                                challenge,
                                cancellationToken);

                        return await CommitFailureAsync(
                            transaction,
                            challenge,
                            user,
                            reason: "RoleNotAssigned",
                            lockedOut: false,
                            cancellationToken);
                    }

                    var codeIsValid =
                        await _userManager
                            .VerifyTwoFactorTokenAsync(
                                user,
                                TokenOptions
                                    .DefaultAuthenticatorProvider,
                                normalizedCode);

                    if (!codeIsValid)
                    {
                        return await HandleInvalidCodeAsync(
                            transaction,
                            challenge,
                            user,
                            cancellationToken);
                    }

                    await _mfaChallengeService
                        .ConsumeAsync(
                            challenge,
                            cancellationToken);

                    if (challenge.Purpose
                        == MfaChallengePurpose
                            .SetupAuthenticator)
                    {
                        var enableResult =
                            await _userManager
                                .SetTwoFactorEnabledAsync(
                                    user,
                                    true);

                        EnsureIdentitySucceeded(
                            enableResult,
                            "habilitar MFA");
                    }

                    var resetResult =
                        await _userManager
                            .ResetAccessFailedCountAsync(
                                user);

                    EnsureIdentitySucceeded(
                        resetResult,
                        "restablecer los intentos fallidos");

                    var issuedTokens =
                        _tokenService.Issue(
                            user,
                            roles,
                            mfaVerified: true);

                    _auditOutboxService.Enqueue(
                        new AuditEvent(
                            EventType:
                                "InicioSesionMfaCompletado",
                            AggregateType:
                                "Usuario",
                            AggregateId:
                                user.Id.ToString(),
                            WasSuccessful:
                                true,
                            Before:
                                null,
                            After:
                                new
                                {
                                    user.Id,
                                    user.UserName,
                                    AuthenticationMethod =
                                        "MfaTotp",
                                    ChallengePurpose =
                                        challenge.Purpose
                                            .ToString(),
                                    SessionExpiresAtUtc =
                                        issuedTokens
                                            .AccessTokenExpiresAtUtc,
                                    RenewalExpiresAtUtc =
                                        issuedTokens
                                            .RefreshTokenExpiresAtUtc
                                }));

                    await _dbContext.SaveChangesAsync(
                        cancellationToken);

                    await transaction.CommitAsync(
                        cancellationToken);

                    return MfaVerificationResult.Success(
                        issuedTokens);
                }
                catch
                {
                    await TryRollbackAsync(
                        transaction,
                        userId);

                    _dbContext.ChangeTracker.Clear();

                    throw;
                }
            });
    }

    private async Task<MfaVerificationResult>
        HandleInvalidCodeAsync(
            IDbContextTransaction transaction,
            MfaChallenge challenge,
            ApplicationUser user,
            CancellationToken cancellationToken)
    {
        await _mfaChallengeService
            .RegisterFailedAttemptAsync(
                challenge,
                cancellationToken);

        var accessFailedResult =
            await _userManager.AccessFailedAsync(
                user);

        EnsureIdentitySucceeded(
            accessFailedResult,
            "registrar el intento MFA fallido");

        var isLockedOut =
            await _userManager
                .IsLockedOutAsync(user);

        if (isLockedOut
            || challenge.FailedAttempts
                >= _identityOptions.Lockout
                    .MaxFailedAccessAttempts)
        {
            await _mfaChallengeService
                .RevokeAsync(
                    challenge,
                    cancellationToken);
        }

        return await CommitFailureAsync(
            transaction,
            challenge,
            user,
            reason: "InvalidAuthenticatorCode",
            lockedOut: isLockedOut,
            cancellationToken);
    }

    private async Task<MfaChallenge?>
        FindActiveChallengeAsync(
            string challengeToken,
            CancellationToken cancellationToken)
    {
        var setupChallenge =
            await _mfaChallengeService
                .FindActiveAsync(
                    challengeToken,
                    MfaChallengePurpose
                        .SetupAuthenticator,
                    cancellationToken);

        if (setupChallenge is not null)
        {
            return setupChallenge;
        }

        return await _mfaChallengeService
            .FindActiveAsync(
                challengeToken,
                MfaChallengePurpose
                    .VerifyAuthenticator,
                cancellationToken);
    }

    private async Task<MfaVerificationResult>
        CommitFailureAsync(
            IDbContextTransaction transaction,
            MfaChallenge? challenge,
            ApplicationUser? user,
            string reason,
            bool lockedOut,
            CancellationToken cancellationToken)
    {
        _auditOutboxService.Enqueue(
            new AuditEvent(
                EventType:
                    "VerificacionMfaRechazada",
                AggregateType:
                    "Autenticacion",
                AggregateId:
                    user?.Id.ToString()
                    ?? challenge?.UserId.ToString()
                    ?? "NoIdentificado",
                WasSuccessful:
                    false,
                Before:
                    null,
                After:
                    new
                    {
                        UserId =
                            user?.Id
                            ?? challenge?.UserId,
                        ChallengeId =
                            challenge?.Id,
                        Reason = reason,
                        FailedAttempts =
                            challenge?.FailedAttempts,
                        LockedOut = lockedOut
                    }));

        await _dbContext.SaveChangesAsync(
            cancellationToken);

        await transaction.CommitAsync(
            cancellationToken);

        return MfaVerificationResult.Failure(
            InvalidCodeOrChallengeError);
    }

    private static bool IsPurposeConsistent(
        MfaChallenge challenge,
        ApplicationUser user)
    {
        return challenge.Purpose switch
        {
            MfaChallengePurpose.SetupAuthenticator =>
                !user.TwoFactorEnabled,

            MfaChallengePurpose.VerifyAuthenticator =>
                user.TwoFactorEnabled,

            _ => false
        };
    }

    private static void EnsureIdentitySucceeded(
        IdentityResult result,
        string operation)
    {
        if (result.Succeeded)
        {
            return;
        }

        var errorCodes =
            string.Join(
                ", ",
                result.Errors.Select(
                    error => error.Code));

        throw new InvalidOperationException(
            $"Identity no pudo {operation}. "
            + $"Errores: {errorCodes}");
    }

    private async Task TryRollbackAsync(
        IDbContextTransaction transaction,
        Guid? userId)
    {
        try
        {
            await transaction.RollbackAsync(
                CancellationToken.None);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(
                exception,
                "No fue posible confirmar el rollback "
                + "de la verificación MFA "
                + "del usuario {UserId}.",
                userId);
        }
    }

    private static bool TryNormalize(
        MfaVerificationCommand command,
        out string normalizedCode)
    {
        normalizedCode = string.Empty;

        if (string.IsNullOrWhiteSpace(
                command.ChallengeToken)
            || command.ChallengeToken.Length
                > MaximumChallengeTokenLength
            || string.IsNullOrWhiteSpace(
                command.Code)
            || command.Code.Length
                > MaximumCodeLength)
        {
            return false;
        }

        normalizedCode =
            command.Code
                .Replace(" ", string.Empty)
                .Replace("-", string.Empty);

        return normalizedCode.Length == 6
            && normalizedCode.All(
                character =>
                    character is >= '0' and <= '9');
    }
}