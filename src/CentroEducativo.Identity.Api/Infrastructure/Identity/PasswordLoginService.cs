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


namespace CentroEducativo.Identity.Api.Infrastructure.Identity;

public sealed class PasswordLoginService
    : IPasswordLoginService
{
    private const int MaximumUserNameLength = 256;
    private const int MaximumPasswordLength = 128;

    private static readonly AuthenticationError
        InvalidRequestError =
            new(
                "Login.InvalidRequest",
                "Los datos de inicio de sesión "
                + "no son válidos.");

    private static readonly AuthenticationError
        InvalidCredentialsError =
            new(
                "Login.InvalidCredentialsOrUnavailable",
                "Las credenciales son inválidas "
                + "o la cuenta no está disponible.");

    private readonly UserManager<ApplicationUser> _userManager;
    private readonly SignInManager<ApplicationUser> _signInManager;
    private readonly ApplicationDbContext _dbContext;
    private readonly IMfaChallengeService _mfaChallengeService;
    private readonly IAuditOutboxService _auditOutboxService;
    private readonly ILogger<PasswordLoginService> _logger;

    public PasswordLoginService(
        UserManager<ApplicationUser> userManager,
        SignInManager<ApplicationUser> signInManager,
        ApplicationDbContext dbContext,
        IMfaChallengeService mfaChallengeService,
        IAuditOutboxService auditOutboxService,
        ILogger<PasswordLoginService> logger)
    {
        _userManager = userManager;
        _signInManager = signInManager;
        _dbContext = dbContext;
        _mfaChallengeService = mfaChallengeService;
        _auditOutboxService = auditOutboxService;
        _logger = logger;
    }

    public async Task<PasswordLoginResult> BeginAsync(
        PasswordLoginCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (!IsValid(command))
        {
            return PasswordLoginResult.Failure(
                InvalidRequestError);
        }

        var userName = command.UserName!.Trim();
        var password = command.Password!;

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
                    var user =
                        await _userManager.FindByNameAsync(
                            userName);

                    userId = user?.Id;

                    cancellationToken
                        .ThrowIfCancellationRequested();

                    if (user is null)
                    {
                        return await CommitFailureAsync(
                            transaction,
                            user: null,
                            userName,
                            reason: "UserNotFound",
                            cancellationToken);
                    }

                    if (!user.Activo)
                    {
                        return await CommitFailureAsync(
                            transaction,
                            user,
                            userName,
                            reason: "InactiveUser",
                            cancellationToken);
                    }

                    var signInResult =
                        await _signInManager
                            .CheckPasswordSignInAsync(
                                user,
                                password,
                                lockoutOnFailure: true);

                    cancellationToken
                        .ThrowIfCancellationRequested();

                    if (!signInResult.Succeeded)
                    {
                        var reason =
                            ResolveFailureReason(
                                signInResult);

                        return await CommitFailureAsync(
                            transaction,
                            user,
                            userName,
                            reason,
                            cancellationToken);
                    }

                    var challengePurpose =
                        user.TwoFactorEnabled
                            ? MfaChallengePurpose
                                .VerifyAuthenticator
                            : MfaChallengePurpose
                                .SetupAuthenticator;

                    var issuedChallenge =
                        await _mfaChallengeService
                            .IssueAsync(
                                user,
                                challengePurpose,
                                cancellationToken);

                    _auditOutboxService.Enqueue(
                        new AuditEvent(
                            EventType:
                                "DesafioMfaEmitido",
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
                                    ChallengePurpose =
                                        issuedChallenge
                                            .Purpose
                                            .ToString(),
                                    issuedChallenge
                                        .ExpiresAtUtc
                                }));

                    await _dbContext.SaveChangesAsync(
                        cancellationToken);

                    await transaction.CommitAsync(
                        cancellationToken);

                    return PasswordLoginResult.Challenge(
                        issuedChallenge);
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

    private async Task<PasswordLoginResult>
        CommitFailureAsync(
            IDbContextTransaction transaction,
            ApplicationUser? user,
            string attemptedUserName,
            string reason,
            CancellationToken cancellationToken)
    {
        _auditOutboxService.Enqueue(
            new AuditEvent(
                EventType:
                    "InicioSesionRechazado",
                AggregateType:
                    "Autenticacion",
                AggregateId:
                    user?.Id.ToString()
                    ?? "NoIdentificado",
                WasSuccessful:
                    false,
                Before:
                    null,
                After:
                    new
                    {
                        UserId = user?.Id,
                        AttemptedUserName =
                            attemptedUserName,
                        Reason = reason,
                        FailedAccessCount =
                            user?.AccessFailedCount
                    }));

        await _dbContext.SaveChangesAsync(
            cancellationToken);

        await transaction.CommitAsync(
            cancellationToken);

        return PasswordLoginResult.Failure(
            InvalidCredentialsError);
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
                + "del inicio de sesión de {UserId}.",
                userId);
        }
    }

    private static bool IsValid(
        PasswordLoginCommand command)
    {
        if (string.IsNullOrWhiteSpace(
                command.UserName)
            || command.UserName.Trim().Length
                > MaximumUserNameLength)
        {
            return false;
        }

        return !string.IsNullOrEmpty(
                command.Password)
            && command.Password.Length
                <= MaximumPasswordLength;
    }

    private static string ResolveFailureReason(
        SignInResult signInResult)
    {
        if (signInResult.IsLockedOut)
        {
            return "LockedOut";
        }

        if (signInResult.IsNotAllowed)
        {
            return "NotAllowed";
        }

        return "InvalidCredentials";
    }
}