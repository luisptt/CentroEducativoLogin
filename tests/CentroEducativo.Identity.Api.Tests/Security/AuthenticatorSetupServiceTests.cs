using System.Text.Json;
using CentroEducativo.Identity.Api.Application.Abstractions.Auditing;
using CentroEducativo.Identity.Api.Application.Abstractions.Authentication;
using CentroEducativo.Identity.Api.Application.Auditing;
using CentroEducativo.Identity.Api.Application.Authentication;
using CentroEducativo.Identity.Api.Domain.Entities;
using CentroEducativo.Identity.Api.Domain.Enums;
using CentroEducativo.Identity.Api.Infrastructure.Persistence;
using CentroEducativo.Identity.Api.Infrastructure.Security.Mfa;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace CentroEducativo.Identity.Api.Tests.Security;

public sealed class AuthenticatorSetupServiceTests
{
    private const string ValidPassword =
        "Clave-Segura_2026!";

    [Fact]
    public async Task PrepareAsync_DesafioValido_DebeGenerarConfiguracion()
    {
        await using var provider = CreateProvider();
        await using var scope =
            provider.CreateAsyncScope();

        var user = await CreateUserAsync(
            scope.ServiceProvider);

        var challengeService =
            scope.ServiceProvider
                .GetRequiredService<IMfaChallengeService>();

        var issued = await challengeService.IssueAsync(
            user,
            MfaChallengePurpose.SetupAuthenticator);

        var setupService =
            scope.ServiceProvider
                .GetRequiredService<
                    IAuthenticatorSetupService>();

        var result = await setupService.PrepareAsync(
            new AuthenticatorSetupCommand(
                issued.ChallengeToken));

        Assert.True(result.Succeeded);

        Assert.False(
            string.IsNullOrWhiteSpace(
                result.SharedKey));

        Assert.Matches(
            "^[A-Za-z2-7]+$",
            result.SharedKey);

        var expectedUri =
            $"otpauth://totp/Centro%20Educativo:"
            + $"{user.UserName}"
            + $"?secret={result.SharedKey}"
            + "&issuer=Centro%20Educativo&digits=6";

        Assert.Equal(
            expectedUri,
            result.AuthenticatorUri);

        Assert.Equal(
            issued.ExpiresAtUtc,
            result.ChallengeExpiresAtUtc);

        Assert.Empty(result.Errors);

        var userManager =
            scope.ServiceProvider
                .GetRequiredService<
                    UserManager<ApplicationUser>>();

        var storedKey =
            await userManager
                .GetAuthenticatorKeyAsync(user);

        Assert.Equal(
            result.SharedKey,
            storedKey);

        Assert.False(
            await userManager
                .GetTwoFactorEnabledAsync(user));

        Assert.NotNull(
            await challengeService.FindActiveAsync(
                issued.ChallengeToken,
                issued.Purpose));

        var dbContext =
            scope.ServiceProvider
                .GetRequiredService<ApplicationDbContext>();

        var storedTokens =
            await dbContext
                .Set<IdentityUserToken<Guid>>()
                .Where(token => token.UserId == user.Id)
                .ToListAsync();

        Assert.Single(storedTokens);

        var audit =
            scope.ServiceProvider
                .GetRequiredService<
                    RecordingAuditOutboxService>();

        var auditEvent =
            Assert.Single(audit.Events);

        Assert.Equal(
            "ConfiguracionMfaIniciada",
            auditEvent.EventType);

        Assert.True(
            auditEvent.WasSuccessful);

        var serializedAudit =
            JsonSerializer.Serialize(auditEvent);

        Assert.DoesNotContain(
            result.SharedKey!,
            serializedAudit);
    }

    [Fact]
    public async Task PrepareAsync_Repetido_DebeConservarMismaClave()
    {
        await using var provider = CreateProvider();
        await using var scope =
            provider.CreateAsyncScope();

        var user = await CreateUserAsync(
            scope.ServiceProvider);

        var challengeService =
            scope.ServiceProvider
                .GetRequiredService<IMfaChallengeService>();

        var issued = await challengeService.IssueAsync(
            user,
            MfaChallengePurpose.SetupAuthenticator);

        var setupService =
            scope.ServiceProvider
                .GetRequiredService<
                    IAuthenticatorSetupService>();

        var first = await setupService.PrepareAsync(
            new AuthenticatorSetupCommand(
                issued.ChallengeToken));

        var second = await setupService.PrepareAsync(
            new AuthenticatorSetupCommand(
                issued.ChallengeToken));

        Assert.True(first.Succeeded);
        Assert.True(second.Succeeded);

        Assert.Equal(
            first.SharedKey,
            second.SharedKey);

        Assert.Equal(
            first.AuthenticatorUri,
            second.AuthenticatorUri);

        var dbContext =
            scope.ServiceProvider
                .GetRequiredService<ApplicationDbContext>();

        var storedTokens =
            await dbContext
                .Set<IdentityUserToken<Guid>>()
                .Where(token => token.UserId == user.Id)
                .ToListAsync();

        Assert.Single(storedTokens);

        var audit =
            scope.ServiceProvider
                .GetRequiredService<
                    RecordingAuditOutboxService>();

        Assert.Equal(2, audit.Events.Count);
    }

    [Fact]
    public async Task PrepareAsync_DesafioInvalido_DebeRechazar()
    {
        await using var provider = CreateProvider();
        await using var scope =
            provider.CreateAsyncScope();

        var user = await CreateUserAsync(
            scope.ServiceProvider);

        var setupService =
            scope.ServiceProvider
                .GetRequiredService<
                    IAuthenticatorSetupService>();

        var challengeService =
            scope.ServiceProvider
                .GetRequiredService<IMfaChallengeService>();

        var invalidResult =
            await setupService.PrepareAsync(
                new AuthenticatorSetupCommand(
                    "desafio-inexistente"));

        var verifyChallenge =
            await challengeService.IssueAsync(
                user,
                MfaChallengePurpose.VerifyAuthenticator);

        var wrongPurposeResult =
            await setupService.PrepareAsync(
                new AuthenticatorSetupCommand(
                    verifyChallenge.ChallengeToken));

        var setupChallenge =
            await challengeService.IssueAsync(
                user,
                MfaChallengePurpose.SetupAuthenticator);

        var timeProvider =
            scope.ServiceProvider
                .GetRequiredService<
                    MutableTimeProvider>();

        timeProvider.Advance(
            TimeSpan.FromMinutes(6));

        var expiredResult =
            await setupService.PrepareAsync(
                new AuthenticatorSetupCommand(
                    setupChallenge.ChallengeToken));

        var rejectedResults =
            new[]
            {
                invalidResult,
                wrongPurposeResult,
                expiredResult
            };

        Assert.All(
            rejectedResults,
            result =>
            {
                Assert.False(result.Succeeded);
                Assert.Null(result.SharedKey);
                Assert.Null(result.AuthenticatorUri);

                Assert.Equal(
                    "Mfa.InvalidOrExpiredChallenge",
                    Assert.Single(result.Errors).Code);
            });

        var audit =
            scope.ServiceProvider
                .GetRequiredService<
                    RecordingAuditOutboxService>();

        Assert.Equal(3, audit.Events.Count);

        Assert.All(
            audit.Events,
            auditEvent =>
            {
                Assert.Equal(
                    "ConfiguracionMfaRechazada",
                    auditEvent.EventType);

                Assert.False(
                    auditEvent.WasSuccessful);
            });
    }

    [Fact]
    public async Task PrepareAsync_UsuarioInactivo_DebeRevocarDesafio()
    {
        await using var provider = CreateProvider();
        await using var scope =
            provider.CreateAsyncScope();

        var user = await CreateUserAsync(
            scope.ServiceProvider);

        var challengeService =
            scope.ServiceProvider
                .GetRequiredService<IMfaChallengeService>();

        var issued = await challengeService.IssueAsync(
            user,
            MfaChallengePurpose.SetupAuthenticator);

        user.Activo = false;

        var userManager =
            scope.ServiceProvider
                .GetRequiredService<
                    UserManager<ApplicationUser>>();

        var updateResult =
            await userManager.UpdateAsync(user);

        Assert.True(updateResult.Succeeded);

        var setupService =
            scope.ServiceProvider
                .GetRequiredService<
                    IAuthenticatorSetupService>();

        var result = await setupService.PrepareAsync(
            new AuthenticatorSetupCommand(
                issued.ChallengeToken));

        Assert.False(result.Succeeded);
        Assert.Null(result.SharedKey);

        await AssertChallengeRevokedAsync(
            scope.ServiceProvider,
            issued.ChallengeToken);
    }

    [Fact]
    public async Task PrepareAsync_UsuarioBloqueado_DebeRevocarDesafio()
    {
        await using var provider = CreateProvider();
        await using var scope =
            provider.CreateAsyncScope();

        var user = await CreateUserAsync(
            scope.ServiceProvider);

        var challengeService =
            scope.ServiceProvider
                .GetRequiredService<IMfaChallengeService>();

        var issued = await challengeService.IssueAsync(
            user,
            MfaChallengePurpose.SetupAuthenticator);

        var userManager =
            scope.ServiceProvider
                .GetRequiredService<
                    UserManager<ApplicationUser>>();

        var lockoutResult =
            await userManager.SetLockoutEndDateAsync(
                user,
                DateTimeOffset.UtcNow.AddHours(1));

        Assert.True(lockoutResult.Succeeded);

        var setupService =
            scope.ServiceProvider
                .GetRequiredService<
                    IAuthenticatorSetupService>();

        var result = await setupService.PrepareAsync(
            new AuthenticatorSetupCommand(
                issued.ChallengeToken));

        Assert.False(result.Succeeded);
        Assert.Null(result.SharedKey);

        await AssertChallengeRevokedAsync(
            scope.ServiceProvider,
            issued.ChallengeToken);
    }

    [Fact]
    public async Task PrepareAsync_MfaYaHabilitado_DebeRevocarDesafio()
    {
        await using var provider = CreateProvider();
        await using var scope =
            provider.CreateAsyncScope();

        var user = await CreateUserAsync(
            scope.ServiceProvider);

        var challengeService =
            scope.ServiceProvider
                .GetRequiredService<IMfaChallengeService>();

        var issued = await challengeService.IssueAsync(
            user,
            MfaChallengePurpose.SetupAuthenticator);

        var userManager =
            scope.ServiceProvider
                .GetRequiredService<
                    UserManager<ApplicationUser>>();

        var enableResult =
            await userManager
                .SetTwoFactorEnabledAsync(
                    user,
                    true);

        Assert.True(enableResult.Succeeded);

        var setupService =
            scope.ServiceProvider
                .GetRequiredService<
                    IAuthenticatorSetupService>();

        var result = await setupService.PrepareAsync(
            new AuthenticatorSetupCommand(
                issued.ChallengeToken));

        Assert.False(result.Succeeded);
        Assert.Null(result.SharedKey);

        await AssertChallengeRevokedAsync(
            scope.ServiceProvider,
            issued.ChallengeToken);
    }

    private static async Task
        AssertChallengeRevokedAsync(
            IServiceProvider services,
            string challengeToken)
    {
        var challengeService =
            services.GetRequiredService<
                IMfaChallengeService>();

        var tokenHash =
            challengeService.HashChallengeToken(
                challengeToken);

        var dbContext =
            services.GetRequiredService<
                ApplicationDbContext>();

        var challenge =
            await dbContext.MfaChallenges
                .SingleAsync(
                    stored =>
                        stored.TokenHash == tokenHash);

        Assert.NotNull(challenge.RevokedAtUtc);
        Assert.Null(challenge.ConsumedAtUtc);
    }

    private static ServiceProvider CreateProvider()
    {
        var services = new ServiceCollection();

        services.AddLogging();
        services.AddHttpContextAccessor();
        services.AddAuthentication();
        services.AddDataProtection();

        var timeProvider =
            new MutableTimeProvider(
                new DateTimeOffset(
                    2026,
                    8,
                    16,
                    12,
                    0,
                    0,
                    TimeSpan.Zero));

        services.AddSingleton(timeProvider);

        services.AddSingleton<TimeProvider>(
            provider =>
                provider.GetRequiredService<
                    MutableTimeProvider>());

        services.AddDbContext<ApplicationDbContext>(
            options =>
            {
                options
                    .UseInMemoryDatabase(
                        $"AuthenticatorSetup-"
                        + $"{Guid.NewGuid():N}")
                    .ConfigureWarnings(
                        warnings =>
                            warnings.Ignore(
                                InMemoryEventId
                                    .TransactionIgnoredWarning));
            });

        services
            .AddIdentityCore<ApplicationUser>(
                options =>
                {
                    options.Password.RequiredLength = 12;
                    options.Password.RequiredUniqueChars = 4;
                    options.Password.RequireDigit = true;
                    options.Password.RequireLowercase = true;
                    options.Password.RequireUppercase = true;
                    options.Password
                        .RequireNonAlphanumeric = true;

                    options.Lockout.AllowedForNewUsers = true;
                    options.Lockout
                        .MaxFailedAccessAttempts = 5;
                    options.Lockout
                        .DefaultLockoutTimeSpan =
                            TimeSpan.FromMinutes(15);
                })
            .AddRoles<IdentityRole<Guid>>()
            .AddEntityFrameworkStores<ApplicationDbContext>()
            .AddSignInManager()
            .AddDefaultTokenProviders();

        services.Configure<MfaChallengeOptions>(
            options =>
            {
                options.LifetimeMinutes = 5;
            });

        services.Configure<MfaAuthenticatorOptions>(
            options =>
            {
                options.Issuer = "Centro Educativo";
            });

        services.AddScoped<
            IMfaChallengeService,
            MfaChallengeService>();

        services.AddScoped<
            IAuthenticatorSetupService,
            AuthenticatorSetupService>();

        services.AddScoped<
            RecordingAuditOutboxService>();

        services.AddScoped<IAuditOutboxService>(
            provider =>
                provider.GetRequiredService<
                    RecordingAuditOutboxService>());

        return services.BuildServiceProvider(
            new ServiceProviderOptions
            {
                ValidateOnBuild = true,
                ValidateScopes = true
            });
    }

    private static async Task<ApplicationUser>
        CreateUserAsync(IServiceProvider services)
    {
        var userManager =
            services.GetRequiredService<
                UserManager<ApplicationUser>>();

        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = "ana.lopez",
            Nombres = "Ana",
            Apellidos = "López",
            PhoneNumber = "55555555",
            Activo = true,
            LockoutEnabled = true
        };

        var createResult =
            await userManager.CreateAsync(
                user,
                ValidPassword);

        Assert.True(
            createResult.Succeeded,
            string.Join(
                " | ",
                createResult.Errors.Select(
                    error => error.Description)));

        return user;
    }

    private sealed class RecordingAuditOutboxService
        : IAuditOutboxService
    {
        public List<AuditEvent> Events { get; } =
            new();

        public void Enqueue(AuditEvent auditEvent)
        {
            ArgumentNullException.ThrowIfNull(
                auditEvent);

            Events.Add(auditEvent);
        }
    }

    private sealed class MutableTimeProvider
        : TimeProvider
    {
        private DateTimeOffset _utcNow;

        public MutableTimeProvider(
            DateTimeOffset utcNow)
        {
            _utcNow = utcNow;
        }

        public override DateTimeOffset GetUtcNow()
        {
            return _utcNow;
        }

        public void Advance(TimeSpan duration)
        {
            _utcNow = _utcNow.Add(duration);
        }
    }
}