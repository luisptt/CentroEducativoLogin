using System.Globalization;
using System.Text.Encodings.Web;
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

public sealed class AuthenticatorSetupService
    : IAuthenticatorSetupService
{
    private const int MaximumChallengeTokenLength = 512;

    private const string AuthenticatorUriFormat =
        "otpauth://totp/{0}:{1}"
        + "?secret={2}&issuer={0}&digits=6";

    private static readonly AuthenticationError
        InvalidRequestError =
            new(
                "Mfa.InvalidRequest",
                "Los datos de configuración MFA "
                + "no son válidos.");

    private static readonly AuthenticationError
        InvalidChallengeError =
            new(
                "Mfa.InvalidOrExpiredChallenge",
                "El desafío MFA no es válido "
                + "o ha expirado.");

    private readonly UserManager<ApplicationUser> _userManager;
    private readonly ApplicationDbContext _dbContext;
    private readonly IMfaChallengeService _mfaChallengeService;
    private readonly IAuditOutboxService _auditOutboxService;
    private readonly MfaAuthenticatorOptions _options;
    private readonly ILogger<AuthenticatorSetupService> _logger;

    public AuthenticatorSetupService(
        UserManager<ApplicationUser> userManager,
        ApplicationDbContext dbContext,
        IMfaChallengeService mfaChallengeService,
        IAuditOutboxService auditOutboxService,
        IOptions<MfaAuthenticatorOptions> options,
        ILogger<AuthenticatorSetupService> logger)
    {
        _userManager = userManager;
        _dbContext = dbContext;
        _mfaChallengeService = mfaChallengeService;
        _auditOutboxService = auditOutboxService;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<AuthenticatorSetupResult> PrepareAsync(
        AuthenticatorSetupCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (!IsValid(command))
        {
            return AuthenticatorSetupResult.Failure(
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
                        await _mfaChallengeService
                            .FindActiveAsync(
                                command.ChallengeToken,
                                MfaChallengePurpose
                                    .SetupAuthenticator,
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
                            cancellationToken);
                    }

                    if (await _userManager
                            .IsLockedOutAsync(user))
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
                            cancellationToken);
                    }

                    if (user.TwoFactorEnabled)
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
                                "AuthenticatorAlreadyEnabled",
                            cancellationToken);
                    }

                    var authenticatorKey =
                        await _userManager
                            .GetAuthenticatorKeyAsync(
                                user);

                    if (string.IsNullOrWhiteSpace(
                            authenticatorKey))
                    {
                        var resetResult =
                            await _userManager
                                .ResetAuthenticatorKeyAsync(
                                    user);

                        if (!resetResult.Succeeded)
                        {
                            throw CreateIdentityException(
                                resetResult);
                        }

                        authenticatorKey =
                            await _userManager
                                .GetAuthenticatorKeyAsync(
                                    user);
                    }

                    if (string.IsNullOrWhiteSpace(
                            authenticatorKey))
                    {
                        throw new InvalidOperationException(
                            "Identity no devolvió una "
                            + "clave Authenticator.");
                    }

                    if (string.IsNullOrWhiteSpace(
                            user.UserName))
                    {
                        throw new InvalidOperationException(
                            "El usuario no tiene un "
                            + "nombre válido.");
                    }

                    var authenticatorUri =
                        BuildAuthenticatorUri(
                            user.UserName,
                            authenticatorKey);

                    _auditOutboxService.Enqueue(
                        new AuditEvent(
                            EventType:
                                "ConfiguracionMfaIniciada",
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
                                    challenge.ExpiresAtUtc
                                }));

                    await _dbContext.SaveChangesAsync(
                        cancellationToken);

                    await transaction.CommitAsync(
                        cancellationToken);

                    return AuthenticatorSetupResult.Success(
                        authenticatorKey,
                        authenticatorUri,
                        challenge.ExpiresAtUtc);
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

    private async Task<AuthenticatorSetupResult>
        CommitFailureAsync(
            IDbContextTransaction transaction,
            MfaChallenge? challenge,
            ApplicationUser? user,
            string reason,
            CancellationToken cancellationToken)
    {
        _auditOutboxService.Enqueue(
            new AuditEvent(
                EventType:
                    "ConfiguracionMfaRechazada",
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
                        Reason = reason
                    }));

        await _dbContext.SaveChangesAsync(
            cancellationToken);

        await transaction.CommitAsync(
            cancellationToken);

        return AuthenticatorSetupResult.Failure(
            InvalidChallengeError);
    }

    private string BuildAuthenticatorUri(
        string userName,
        string authenticatorKey)
    {
        var encodedIssuer =
            UrlEncoder.Default.Encode(
                _options.Issuer.Trim());

        var encodedUserName =
            UrlEncoder.Default.Encode(
                userName);

        return string.Format(
            CultureInfo.InvariantCulture,
            AuthenticatorUriFormat,
            encodedIssuer,
            encodedUserName,
            authenticatorKey);
    }

    private static InvalidOperationException
        CreateIdentityException(
            IdentityResult identityResult)
    {
        var errorCodes =
            string.Join(
                ", ",
                identityResult.Errors.Select(
                    error => error.Code));

        return new InvalidOperationException(
            "No fue posible generar la clave "
            + $"Authenticator. Errores: {errorCodes}");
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
                + "de la configuración MFA "
                + "del usuario {UserId}.",
                userId);
        }
    }

    private static bool IsValid(
        AuthenticatorSetupCommand command)
    {
        return !string.IsNullOrWhiteSpace(
                command.ChallengeToken)
            && command.ChallengeToken.Length
                <= MaximumChallengeTokenLength;
    }
}