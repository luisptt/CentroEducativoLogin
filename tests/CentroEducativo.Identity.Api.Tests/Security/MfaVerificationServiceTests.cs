using System.Buffers.Binary;
using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Cryptography;
using System.Text.Json;
using CentroEducativo.Identity.Api.Application.Abstractions.Auditing;
using CentroEducativo.Identity.Api.Application.Abstractions.Authentication;
using CentroEducativo.Identity.Api.Application.Auditing;
using CentroEducativo.Identity.Api.Application.Authentication;
using CentroEducativo.Identity.Api.Domain.Constants;
using CentroEducativo.Identity.Api.Domain.Entities;
using CentroEducativo.Identity.Api.Domain.Enums;
using CentroEducativo.Identity.Api.Infrastructure.Persistence;
using CentroEducativo.Identity.Api.Infrastructure.Security.Jwt;
using CentroEducativo.Identity.Api.Infrastructure.Security.Mfa;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;

namespace CentroEducativo.Identity.Api.Tests.Security;

public sealed class MfaVerificationServiceTests
{
    private const string ValidPassword =
        "Clave-Segura_2026!";

    [Fact]
    public async Task VerifyAsync_ConfiguracionValida_DebeHabilitarMfaYEmitirTokens()
    {
        await using var provider = CreateProvider();
        await using var scope =
            provider.CreateAsyncScope();

        var scenario =
            await CreateScenarioAsync(
                scope.ServiceProvider,
                MfaChallengePurpose.SetupAuthenticator);

        var service =
            scope.ServiceProvider
                .GetRequiredService<
                    IMfaVerificationService>();

        var formattedCode =
            $"{scenario.Code[..3]}-"
            + $"{scenario.Code[3..]}";

        var result = await service.VerifyAsync(
            new MfaVerificationCommand(
                scenario.Challenge.ChallengeToken,
                formattedCode));

        Assert.True(result.Succeeded);
        Assert.Empty(result.Errors);

        Assert.False(
            string.IsNullOrWhiteSpace(
                result.AccessToken));

        Assert.False(
            string.IsNullOrWhiteSpace(
                result.RefreshToken));

        Assert.Equal(
            CreateTestTime().AddMinutes(10),
            result.AccessTokenExpiresAtUtc);

        Assert.Equal(
            CreateTestTime().AddDays(7),
            result.RefreshTokenExpiresAtUtc);

        var userManager =
            scope.ServiceProvider
                .GetRequiredService<
                    UserManager<ApplicationUser>>();

        Assert.True(
            await userManager
                .GetTwoFactorEnabledAsync(
                    scenario.User));

        var dbContext =
            scope.ServiceProvider
                .GetRequiredService<ApplicationDbContext>();

        var storedChallenge =
            await dbContext.MfaChallenges
                .SingleAsync(
                    challenge =>
                        challenge.Id
                        == scenario.Challenge.ChallengeId);

        Assert.NotNull(
            storedChallenge.ConsumedAtUtc);

        Assert.Null(
            storedChallenge.RevokedAtUtc);

        var storedRefreshToken =
            Assert.Single(
                await dbContext.RefreshTokens
                    .ToListAsync());

        Assert.NotEqual(
            result.RefreshToken,
            storedRefreshToken.TokenHash);

        var tokenService =
            scope.ServiceProvider
                .GetRequiredService<
                    IAuthenticationTokenService>();

        Assert.Equal(
            tokenService.HashRefreshToken(
                result.RefreshToken!),
            storedRefreshToken.TokenHash);

        Assert.Matches(
            "^[0-9A-F]{64}$",
            storedRefreshToken.TokenHash);

        var jwt =
            new JwtSecurityTokenHandler()
                .ReadJwtToken(
                    result.AccessToken);

        Assert.Equal(
            SecurityAlgorithms.HmacSha512,
            jwt.Header.Alg);

        Assert.Contains(
            jwt.Claims,
            claim =>
                claim.Type == "amr"
                && claim.Value == "mfa");

        Assert.Contains(
            jwt.Claims,
            claim =>
                claim.Type == "role"
                && claim.Value
                    == ApplicationRoles.Teacher);

        var audit =
            scope.ServiceProvider
                .GetRequiredService<
                    RecordingAuditOutboxService>();

        var auditEvent =
            Assert.Single(audit.Events);

        Assert.Equal(
            "InicioSesionMfaCompletado",
            auditEvent.EventType);

        Assert.True(
            auditEvent.WasSuccessful);

        var serializedAudit =
            JsonSerializer.Serialize(auditEvent);

        Assert.DoesNotContain(
            result.AccessToken!,
            serializedAudit);

        Assert.DoesNotContain(
            result.RefreshToken!,
            serializedAudit);

        Assert.DoesNotContain(
            storedRefreshToken.TokenHash,
            serializedAudit);
    }

    [Fact]
    public async Task VerifyAsync_IngresoConMfa_DebeEmitirTokens()
    {
        await using var provider = CreateProvider();
        await using var scope =
            provider.CreateAsyncScope();

        var scenario =
            await CreateScenarioAsync(
                scope.ServiceProvider,
                MfaChallengePurpose.VerifyAuthenticator);

        var service =
            scope.ServiceProvider
                .GetRequiredService<
                    IMfaVerificationService>();

        var result = await service.VerifyAsync(
            new MfaVerificationCommand(
                scenario.Challenge.ChallengeToken,
                scenario.Code));

        Assert.True(result.Succeeded);
        Assert.NotNull(result.AccessToken);
        Assert.NotNull(result.RefreshToken);

        var dbContext =
            scope.ServiceProvider
                .GetRequiredService<ApplicationDbContext>();

        Assert.Single(
            await dbContext.RefreshTokens
                .ToListAsync());

        var challenge =
            await dbContext.MfaChallenges
                .SingleAsync();

        Assert.NotNull(challenge.ConsumedAtUtc);
        Assert.Null(challenge.RevokedAtUtc);
    }

    [Fact]
    public async Task VerifyAsync_CodigoIncorrecto_DebeIncrementarIntentos()
    {
        await using var provider = CreateProvider();
        await using var scope =
            provider.CreateAsyncScope();

        var scenario =
            await CreateScenarioAsync(
                scope.ServiceProvider,
                MfaChallengePurpose.VerifyAuthenticator);

        var service =
            scope.ServiceProvider
                .GetRequiredService<
                    IMfaVerificationService>();

        var result = await service.VerifyAsync(
            new MfaVerificationCommand(
                scenario.Challenge.ChallengeToken,
                GetInvalidCode(scenario.Code)));

        Assert.False(result.Succeeded);
        Assert.Null(result.AccessToken);
        Assert.Null(result.RefreshToken);

        Assert.Equal(
            "Mfa.InvalidCodeOrChallenge",
            Assert.Single(result.Errors).Code);

        var dbContext =
            scope.ServiceProvider
                .GetRequiredService<ApplicationDbContext>();

        var challenge =
            await dbContext.MfaChallenges
                .SingleAsync();

        Assert.Equal(1, challenge.FailedAttempts);
        Assert.Null(challenge.ConsumedAtUtc);
        Assert.Null(challenge.RevokedAtUtc);

        Assert.Empty(
            await dbContext.RefreshTokens
                .ToListAsync());

        var userManager =
            scope.ServiceProvider
                .GetRequiredService<
                    UserManager<ApplicationUser>>();

        var user =
            await userManager.FindByIdAsync(
                scenario.User.Id.ToString());

        Assert.NotNull(user);
        Assert.Equal(1, user.AccessFailedCount);

        var audit =
            scope.ServiceProvider
                .GetRequiredService<
                    RecordingAuditOutboxService>();

        var auditEvent =
            Assert.Single(audit.Events);

        Assert.Equal(
            "VerificacionMfaRechazada",
            auditEvent.EventType);

        Assert.False(auditEvent.WasSuccessful);
    }

    [Fact]
    public async Task VerifyAsync_CincoCodigosIncorrectos_DebeBloquearYRevocar()
    {
        await using var provider = CreateProvider();
        await using var scope =
            provider.CreateAsyncScope();

        var scenario =
            await CreateScenarioAsync(
                scope.ServiceProvider,
                MfaChallengePurpose.VerifyAuthenticator);

        var service =
            scope.ServiceProvider
                .GetRequiredService<
                    IMfaVerificationService>();

        var invalidCode =
            GetInvalidCode(scenario.Code);

        for (var attempt = 0; attempt < 5; attempt++)
        {
            var result = await service.VerifyAsync(
                new MfaVerificationCommand(
                    scenario.Challenge.ChallengeToken,
                    invalidCode));

            Assert.False(result.Succeeded);
        }

        var userManager =
            scope.ServiceProvider
                .GetRequiredService<
                    UserManager<ApplicationUser>>();

        var user =
            await userManager.FindByIdAsync(
                scenario.User.Id.ToString());

        Assert.NotNull(user);

        Assert.True(
            await userManager.IsLockedOutAsync(user));

        var dbContext =
            scope.ServiceProvider
                .GetRequiredService<ApplicationDbContext>();

        var challenge =
            await dbContext.MfaChallenges
                .SingleAsync();

        Assert.Equal(5, challenge.FailedAttempts);
        Assert.NotNull(challenge.RevokedAtUtc);
        Assert.Null(challenge.ConsumedAtUtc);

        Assert.Empty(
            await dbContext.RefreshTokens
                .ToListAsync());

        var audit =
            scope.ServiceProvider
                .GetRequiredService<
                    RecordingAuditOutboxService>();

        Assert.Equal(5, audit.Events.Count);
    }

    [Fact]
    public async Task VerifyAsync_DesafioConsumido_DebeImpedirReutilizacion()
    {
        await using var provider = CreateProvider();
        await using var scope =
            provider.CreateAsyncScope();

        var scenario =
            await CreateScenarioAsync(
                scope.ServiceProvider,
                MfaChallengePurpose.VerifyAuthenticator);

        var service =
            scope.ServiceProvider
                .GetRequiredService<
                    IMfaVerificationService>();

        var command =
            new MfaVerificationCommand(
                scenario.Challenge.ChallengeToken,
                scenario.Code);

        var first = await service.VerifyAsync(command);
        var second = await service.VerifyAsync(command);

        Assert.True(first.Succeeded);
        Assert.False(second.Succeeded);

        Assert.Equal(
            "Mfa.InvalidCodeOrChallenge",
            Assert.Single(second.Errors).Code);

        var dbContext =
            scope.ServiceProvider
                .GetRequiredService<ApplicationDbContext>();

        Assert.Single(
            await dbContext.RefreshTokens
                .ToListAsync());

        var challenge =
            await dbContext.MfaChallenges
                .SingleAsync();

        Assert.NotNull(challenge.ConsumedAtUtc);

        var audit =
            scope.ServiceProvider
                .GetRequiredService<
                    RecordingAuditOutboxService>();

        Assert.Equal(2, audit.Events.Count);
    }

    [Fact]
    public async Task VerifyAsync_UsuarioSinRol_DebeRevocarDesafio()
    {
        await using var provider = CreateProvider();
        await using var scope =
            provider.CreateAsyncScope();

        var scenario =
            await CreateScenarioAsync(
                scope.ServiceProvider,
                MfaChallengePurpose.SetupAuthenticator,
                assignRole: false);

        var service =
            scope.ServiceProvider
                .GetRequiredService<
                    IMfaVerificationService>();

        var result = await service.VerifyAsync(
            new MfaVerificationCommand(
                scenario.Challenge.ChallengeToken,
                scenario.Code));

        Assert.False(result.Succeeded);
        Assert.Null(result.AccessToken);

        await AssertChallengeRevokedAsync(
            scope.ServiceProvider,
            scenario.Challenge.ChallengeToken);

        var userManager =
            scope.ServiceProvider
                .GetRequiredService<
                    UserManager<ApplicationUser>>();

        Assert.False(
            await userManager
                .GetTwoFactorEnabledAsync(
                    scenario.User));
    }

    [Fact]
    public async Task VerifyAsync_UsuarioInactivo_DebeRevocarDesafio()
    {
        await using var provider = CreateProvider();
        await using var scope =
            provider.CreateAsyncScope();

        var scenario =
            await CreateScenarioAsync(
                scope.ServiceProvider,
                MfaChallengePurpose.SetupAuthenticator);

        scenario.User.Activo = false;

        var userManager =
            scope.ServiceProvider
                .GetRequiredService<
                    UserManager<ApplicationUser>>();

        var updateResult =
            await userManager.UpdateAsync(
                scenario.User);

        Assert.True(updateResult.Succeeded);

        var service =
            scope.ServiceProvider
                .GetRequiredService<
                    IMfaVerificationService>();

        var result = await service.VerifyAsync(
            new MfaVerificationCommand(
                scenario.Challenge.ChallengeToken,
                scenario.Code));

        Assert.False(result.Succeeded);
        Assert.Null(result.AccessToken);

        await AssertChallengeRevokedAsync(
            scope.ServiceProvider,
            scenario.Challenge.ChallengeToken);
    }

    [Fact]
    public async Task VerifyAsync_DatosInvalidos_DebeRechazarSinAuditar()
    {
        await using var provider = CreateProvider();
        await using var scope =
            provider.CreateAsyncScope();

        var service =
            scope.ServiceProvider
                .GetRequiredService<
                    IMfaVerificationService>();

        var invalidCommands =
            new[]
            {
                new MfaVerificationCommand(
                    null,
                    "123456"),

                new MfaVerificationCommand(
                    "desafio",
                    "12345A"),

                new MfaVerificationCommand(
                    "desafio",
                    new string('1', 33))
            };

        foreach (var command in invalidCommands)
        {
            var result =
                await service.VerifyAsync(command);

            Assert.False(result.Succeeded);

            Assert.Equal(
                "Mfa.InvalidRequest",
                Assert.Single(result.Errors).Code);

            Assert.Null(result.AccessToken);
            Assert.Null(result.RefreshToken);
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
            await dbContext.RefreshTokens
                .ToListAsync());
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

        Assert.Empty(
            await dbContext.RefreshTokens
                .ToListAsync());
    }

    private static string GetInvalidCode(
        string validCode)
    {
        return string.Equals(
                validCode,
                "000000",
                StringComparison.Ordinal)
            ? "000001"
            : "000000";
    }

    private static string GenerateAuthenticatorCode(
        string sharedKey)
    {
        var secret = DecodeBase32(sharedKey);

        Span<byte> counterBytes = stackalloc byte[8];

        var counter =
            DateTimeOffset.UtcNow
                .ToUnixTimeSeconds() / 30;

        BinaryPrimitives.WriteInt64BigEndian(
            counterBytes,
            counter);

        var hash = HMACSHA1.HashData(
            secret,
            counterBytes);

        var offset = hash[^1] & 0x0F;

        var binaryCode =
            ((hash[offset] & 0x7F) << 24)
            | (hash[offset + 1] << 16)
            | (hash[offset + 2] << 8)
            | hash[offset + 3];

        var code = binaryCode % 1_000_000;

        CryptographicOperations.ZeroMemory(secret);
        CryptographicOperations.ZeroMemory(hash);

        return code.ToString(
            "D6",
            CultureInfo.InvariantCulture);
    }

    private static byte[] DecodeBase32(
        string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(
            value);

        var normalized = value
            .Replace(" ", string.Empty)
            .Replace("-", string.Empty)
            .TrimEnd('=')
            .ToUpperInvariant();

        var result =
            new byte[normalized.Length * 5 / 8];

        var buffer = 0;
        var bufferedBits = 0;
        var outputIndex = 0;

        foreach (var character in normalized)
        {
            var digit = character switch
            {
                >= 'A' and <= 'Z' =>
                    character - 'A',

                >= '2' and <= '7' =>
                    character - '2' + 26,

                _ => throw new FormatException(
                    "La clave Authenticator no tiene "
                    + "formato Base32 válido.")
            };

            buffer = (buffer << 5) | digit;
            bufferedBits += 5;

            if (bufferedBits < 8)
            {
                continue;
            }

            bufferedBits -= 8;

            result[outputIndex++] =
                (byte)(buffer >> bufferedBits);

            buffer &=
                (1 << bufferedBits) - 1;
        }

        return result[..outputIndex];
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
                CreateTestTime()));

        services.AddDbContext<ApplicationDbContext>(
            options =>
            {
                options
                    .UseInMemoryDatabase(
                        $"MfaVerification-"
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

        services.Configure<JwtOptions>(
            options =>
            {
                options.Issuer =
                    "CentroEducativo.Identity.Api";

                options.Audience =
                    "CentroEducativo.Angular";

                options.SigningKey =
                    Convert.ToBase64String(
                        Enumerable.Repeat(
                                (byte)0x5A,
                                64)
                            .ToArray());

                options.AccessTokenMinutes = 10;
                options.RefreshTokenDays = 7;
            });

        services.AddScoped<
            IMfaChallengeService,
            MfaChallengeService>();

        services.AddScoped<
            IAuthenticationTokenService,
            JwtAuthenticationTokenService>();

        services.AddScoped<
            IMfaVerificationService,
            MfaVerificationService>();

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

    private static async Task<AuthenticationScenario>
        CreateScenarioAsync(
            IServiceProvider services,
            MfaChallengePurpose purpose,
            bool assignRole = true)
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

        if (assignRole)
        {
            var roleManager =
                services.GetRequiredService<
                    RoleManager<IdentityRole<Guid>>>();

            var roleResult =
                await roleManager.CreateAsync(
                    new IdentityRole<Guid>
                    {
                        Id = Guid.NewGuid(),
                        Name = ApplicationRoles.Teacher
                    });

            Assert.True(roleResult.Succeeded);

            var addRoleResult =
                await userManager.AddToRoleAsync(
                    user,
                    ApplicationRoles.Teacher);

            Assert.True(addRoleResult.Succeeded);
        }

        var resetKeyResult =
            await userManager
                .ResetAuthenticatorKeyAsync(user);

        Assert.True(resetKeyResult.Succeeded);

        if (purpose
            == MfaChallengePurpose.VerifyAuthenticator)
        {
            var enableResult =
                await userManager
                    .SetTwoFactorEnabledAsync(
                        user,
                        true);

            Assert.True(enableResult.Succeeded);
        }

        var challengeService =
            services.GetRequiredService<
                IMfaChallengeService>();

        var challenge =
            await challengeService.IssueAsync(
                user,
                purpose);

        var authenticatorKey =
            await userManager
                .GetAuthenticatorKeyAsync(user);

        Assert.False(
            string.IsNullOrWhiteSpace(
                authenticatorKey));

        var code =
            GenerateAuthenticatorCode(
                authenticatorKey!);

        Assert.Matches(
            "^[0-9]{6}$",
            code);

        return new AuthenticationScenario(
            user,
            challenge,
            code);
    }

    private static DateTimeOffset CreateTestTime()
    {
        return new DateTimeOffset(
            2026,
            8,
            16,
            12,
            0,
            0,
            TimeSpan.Zero);
    }

    private sealed record AuthenticationScenario(
        ApplicationUser User,
        IssuedMfaChallenge Challenge,
        string Code);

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