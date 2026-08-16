using CentroEducativo.Identity.Api.Application.Abstractions.Auditing;
using CentroEducativo.Identity.Api.Application.Abstractions.Authentication;
using CentroEducativo.Identity.Api.Application.Auditing;
using CentroEducativo.Identity.Api.Application.Authentication;
using CentroEducativo.Identity.Api.Domain.Entities;
using CentroEducativo.Identity.Api.Domain.Enums;
using CentroEducativo.Identity.Api.Infrastructure.Identity;
using CentroEducativo.Identity.Api.Infrastructure.Persistence;
using CentroEducativo.Identity.Api.Infrastructure.Security.Mfa;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace CentroEducativo.Identity.Api.Tests.Identity;

public sealed class PasswordLoginServiceTests
{
    private const string ValidPassword =
        "Clave-Segura_2026!";

    [Fact]
    public async Task BeginAsync_UsuarioSinMfa_DebeSolicitarConfiguracion()
    {
        await using var provider = CreateProvider();
        await using var scope =
            provider.CreateAsyncScope();

        var user = await CreateUserAsync(
            scope.ServiceProvider,
            twoFactorEnabled: false);

        var service =
            scope.ServiceProvider
                .GetRequiredService<IPasswordLoginService>();

        var result = await service.BeginAsync(
            new PasswordLoginCommand(
                user.UserName,
                ValidPassword));

        Assert.True(result.CredentialsAccepted);

        Assert.Equal(
            MfaChallengePurpose.SetupAuthenticator,
            result.ChallengePurpose);

        Assert.False(
            string.IsNullOrWhiteSpace(
                result.ChallengeToken));

        Assert.NotNull(
            result.ChallengeExpiresAtUtc);

        Assert.Empty(result.Errors);

        var dbContext =
            scope.ServiceProvider
                .GetRequiredService<ApplicationDbContext>();

        var challenge = Assert.Single(
            await dbContext.MfaChallenges
                .ToListAsync());

        Assert.Equal(user.Id, challenge.UserId);

        Assert.Equal(
            MfaChallengePurpose.SetupAuthenticator,
            challenge.Purpose);

        var audit =
            scope.ServiceProvider
                .GetRequiredService<
                    RecordingAuditOutboxService>();

        var auditEvent =
            Assert.Single(audit.Events);

        Assert.Equal(
            "DesafioMfaEmitido",
            auditEvent.EventType);

        Assert.True(
            auditEvent.WasSuccessful);
    }

    [Fact]
    public async Task BeginAsync_UsuarioConMfa_DebeSolicitarVerificacion()
    {
        await using var provider = CreateProvider();
        await using var scope =
            provider.CreateAsyncScope();

        var user = await CreateUserAsync(
            scope.ServiceProvider,
            twoFactorEnabled: true);

        var service =
            scope.ServiceProvider
                .GetRequiredService<IPasswordLoginService>();

        var result = await service.BeginAsync(
            new PasswordLoginCommand(
                user.UserName,
                ValidPassword));

        Assert.True(result.CredentialsAccepted);

        Assert.Equal(
            MfaChallengePurpose.VerifyAuthenticator,
            result.ChallengePurpose);

        var dbContext =
            scope.ServiceProvider
                .GetRequiredService<ApplicationDbContext>();

        var challenge =
            await dbContext.MfaChallenges
                .SingleAsync();

        Assert.Equal(
            MfaChallengePurpose.VerifyAuthenticator,
            challenge.Purpose);
    }

    [Fact]
    public async Task BeginAsync_ClaveIncorrecta_DebeIncrementarIntentos()
    {
        await using var provider = CreateProvider();
        await using var scope =
            provider.CreateAsyncScope();

        var user = await CreateUserAsync(
            scope.ServiceProvider);

        var service =
            scope.ServiceProvider
                .GetRequiredService<IPasswordLoginService>();

        var result = await service.BeginAsync(
            new PasswordLoginCommand(
                user.UserName,
                "Clave-Incorrecta_2026!"));

        Assert.False(result.CredentialsAccepted);
        Assert.Null(result.ChallengeToken);
        Assert.Null(result.ChallengePurpose);

        var error = Assert.Single(result.Errors);

        Assert.Equal(
            "Login.InvalidCredentialsOrUnavailable",
            error.Code);

        var userManager =
            scope.ServiceProvider
                .GetRequiredService<
                    UserManager<ApplicationUser>>();

        var persistedUser =
            await userManager.FindByIdAsync(
                user.Id.ToString());

        Assert.NotNull(persistedUser);

        Assert.Equal(
            1,
            persistedUser.AccessFailedCount);

        var dbContext =
            scope.ServiceProvider
                .GetRequiredService<ApplicationDbContext>();

        Assert.Empty(
            await dbContext.MfaChallenges
                .ToListAsync());

        var audit =
            scope.ServiceProvider
                .GetRequiredService<
                    RecordingAuditOutboxService>();

        var auditEvent =
            Assert.Single(audit.Events);

        Assert.Equal(
            "InicioSesionRechazado",
            auditEvent.EventType);

        Assert.False(
            auditEvent.WasSuccessful);
    }

    [Fact]
    public async Task BeginAsync_CincoFallos_DebeBloquearCuenta()
    {
        await using var provider = CreateProvider();
        await using var scope =
            provider.CreateAsyncScope();

        var user = await CreateUserAsync(
            scope.ServiceProvider);

        var service =
            scope.ServiceProvider
                .GetRequiredService<IPasswordLoginService>();

        for (var attempt = 0; attempt < 5; attempt++)
        {
            var failedResult =
                await service.BeginAsync(
                    new PasswordLoginCommand(
                        user.UserName,
                        "Clave-Incorrecta_2026!"));

            Assert.False(
                failedResult.CredentialsAccepted);
        }

        var userManager =
            scope.ServiceProvider
                .GetRequiredService<
                    UserManager<ApplicationUser>>();

        var persistedUser =
            await userManager.FindByIdAsync(
                user.Id.ToString());

        Assert.NotNull(persistedUser);

        Assert.True(
            await userManager.IsLockedOutAsync(
                persistedUser));

        var correctPasswordResult =
            await service.BeginAsync(
                new PasswordLoginCommand(
                    user.UserName,
                    ValidPassword));

        Assert.False(
            correctPasswordResult
                .CredentialsAccepted);

        Assert.Equal(
            "Login.InvalidCredentialsOrUnavailable",
            Assert.Single(
                    correctPasswordResult.Errors)
                .Code);

        var dbContext =
            scope.ServiceProvider
                .GetRequiredService<ApplicationDbContext>();

        Assert.Empty(
            await dbContext.MfaChallenges
                .ToListAsync());

        var audit =
            scope.ServiceProvider
                .GetRequiredService<
                    RecordingAuditOutboxService>();

        Assert.Equal(6, audit.Events.Count);
    }

    [Fact]
    public async Task BeginAsync_UsuarioInexistenteOInactivo_DebeResponderIgual()
    {
        await using var provider = CreateProvider();
        await using var scope =
            provider.CreateAsyncScope();

        var inactiveUser =
            await CreateUserAsync(
                scope.ServiceProvider,
                userName: "usuario.inactivo",
                active: false);

        var service =
            scope.ServiceProvider
                .GetRequiredService<IPasswordLoginService>();

        var unknownResult =
            await service.BeginAsync(
                new PasswordLoginCommand(
                    "usuario.inexistente",
                    ValidPassword));

        var inactiveResult =
            await service.BeginAsync(
                new PasswordLoginCommand(
                    inactiveUser.UserName,
                    ValidPassword));

        Assert.False(
            unknownResult.CredentialsAccepted);

        Assert.False(
            inactiveResult.CredentialsAccepted);

        Assert.Equal(
            Assert.Single(unknownResult.Errors),
            Assert.Single(inactiveResult.Errors));

        Assert.Null(unknownResult.ChallengeToken);
        Assert.Null(inactiveResult.ChallengeToken);

        var dbContext =
            scope.ServiceProvider
                .GetRequiredService<ApplicationDbContext>();

        Assert.Empty(
            await dbContext.MfaChallenges
                .ToListAsync());

        var audit =
            scope.ServiceProvider
                .GetRequiredService<
                    RecordingAuditOutboxService>();

        Assert.Equal(2, audit.Events.Count);

        Assert.All(
            audit.Events,
            auditEvent =>
            {
                Assert.Equal(
                    "InicioSesionRechazado",
                    auditEvent.EventType);

                Assert.False(
                    auditEvent.WasSuccessful);
            });
    }

    [Fact]
    public async Task BeginAsync_DatosInvalidos_DebeRechazarSinAuditar()
    {
        await using var provider = CreateProvider();
        await using var scope =
            provider.CreateAsyncScope();

        var service =
            scope.ServiceProvider
                .GetRequiredService<IPasswordLoginService>();

        var invalidCommands =
            new[]
            {
                new PasswordLoginCommand(
                    " ",
                    ValidPassword),

                new PasswordLoginCommand(
                    "ana.lopez",
                    null),

                new PasswordLoginCommand(
                    "ana.lopez",
                    new string('x', 129))
            };

        foreach (var command in invalidCommands)
        {
            var result =
                await service.BeginAsync(command);

            Assert.False(
                result.CredentialsAccepted);

            Assert.Equal(
                "Login.InvalidRequest",
                Assert.Single(result.Errors).Code);

            Assert.Null(result.ChallengeToken);
        }

        var audit =
            scope.ServiceProvider
                .GetRequiredService<
                    RecordingAuditOutboxService>();

        Assert.Empty(audit.Events);

        var dbContext =
            scope.ServiceProvider
                .GetRequiredService<ApplicationDbContext>();

        Assert.Empty(
            await dbContext.MfaChallenges
                .ToListAsync());
    }

    private static ServiceProvider CreateProvider()
    {
        var services = new ServiceCollection();

        services.AddLogging();
        services.AddHttpContextAccessor();
        services.AddAuthentication();
        services.AddDataProtection();

        services.AddSingleton<TimeProvider>(
            new FixedTimeProvider(
                new DateTimeOffset(
                    2026,
                    8,
                    16,
                    12,
                    0,
                    0,
                    TimeSpan.Zero)));

        services.AddDbContext<ApplicationDbContext>(
            options =>
            {
                options
                    .UseInMemoryDatabase(
                        $"PasswordLogin-{Guid.NewGuid():N}")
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

                    options.User.RequireUniqueEmail = false;
                    options.User
                        .AllowedUserNameCharacters =
                            "abcdefghijklmnopqrstuvwxyz"
                            + "ABCDEFGHIJKLMNOPQRSTUVWXYZ"
                            + "0123456789-._";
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

        services.AddScoped<
            IMfaChallengeService,
            MfaChallengeService>();

        services.AddScoped<
            RecordingAuditOutboxService>();

        services.AddScoped<IAuditOutboxService>(
            provider =>
                provider.GetRequiredService<
                    RecordingAuditOutboxService>());

        services.AddScoped<
            IPasswordLoginService,
            PasswordLoginService>();

        return services.BuildServiceProvider(
            new ServiceProviderOptions
            {
                ValidateOnBuild = true,
                ValidateScopes = true
            });
    }

    private static async Task<ApplicationUser>
        CreateUserAsync(
            IServiceProvider services,
            string userName = "ana.lopez",
            bool active = true,
            bool twoFactorEnabled = false)
    {
        var userManager =
            services.GetRequiredService<
                UserManager<ApplicationUser>>();

        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = userName,
            Nombres = "Ana",
            Apellidos = "López",
            PhoneNumber = "55555555",
            Activo = active,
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

        if (twoFactorEnabled)
        {
            var twoFactorResult =
                await userManager
                    .SetTwoFactorEnabledAsync(
                        user,
                        true);

            Assert.True(
                twoFactorResult.Succeeded);
        }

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

    private sealed class FixedTimeProvider
        : TimeProvider
    {
        private readonly DateTimeOffset _utcNow;

        public FixedTimeProvider(
            DateTimeOffset utcNow)
        {
            _utcNow = utcNow;
        }

        public override DateTimeOffset GetUtcNow()
        {
            return _utcNow;
        }
    }
}