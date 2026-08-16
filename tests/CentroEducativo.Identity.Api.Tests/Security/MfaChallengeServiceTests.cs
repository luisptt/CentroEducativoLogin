using CentroEducativo.Identity.Api.Domain.Entities;
using CentroEducativo.Identity.Api.Domain.Enums;
using CentroEducativo.Identity.Api.Infrastructure.Persistence;
using CentroEducativo.Identity.Api.Infrastructure.Security.Mfa;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CentroEducativo.Identity.Api.Tests.Security;

public sealed class MfaChallengeServiceTests
{
    [Fact]
    public async Task IssueAsync_DatosValidos_DebeGuardarSoloHash()
    {
        var now = CreateTestTime();

        var service = CreateService(
            now,
            out var dbContext,
            out _);

        await using (dbContext)
        {
            var issued = await service.IssueAsync(
                CreateActiveUser(),
                MfaChallengePurpose.VerifyAuthenticator);

            Assert.NotEqual(
                Guid.Empty,
                issued.ChallengeId);

            Assert.Matches(
                "^[A-Za-z0-9_-]+$",
                issued.ChallengeToken);

            Assert.Equal(
                MfaChallengePurpose.VerifyAuthenticator,
                issued.Purpose);

            Assert.Equal(
                now.AddMinutes(5),
                issued.ExpiresAtUtc);

            var stored = Assert.Single(
                await dbContext.MfaChallenges
                    .ToListAsync());

            Assert.Equal(
                issued.ChallengeId,
                stored.Id);

            Assert.NotEqual(
                issued.ChallengeToken,
                stored.TokenHash);

            Assert.Equal(
                service.HashChallengeToken(
                    issued.ChallengeToken),
                stored.TokenHash);

            Assert.Matches(
                "^[0-9A-F]{64}$",
                stored.TokenHash);

            Assert.Null(stored.ConsumedAtUtc);
            Assert.Null(stored.RevokedAtUtc);
            Assert.Equal(0, stored.FailedAttempts);
        }
    }

    [Fact]
    public async Task IssueAsync_SegundaVez_DebeRevocarAnterior()
    {
        var service = CreateService(
            CreateTestTime(),
            out var dbContext,
            out _);

        await using (dbContext)
        {
            var user = CreateActiveUser();

            var first = await service.IssueAsync(
                user,
                MfaChallengePurpose.VerifyAuthenticator);

            var second = await service.IssueAsync(
                user,
                MfaChallengePurpose.VerifyAuthenticator);

            Assert.NotEqual(
                first.ChallengeToken,
                second.ChallengeToken);

            var challenges =
                await dbContext.MfaChallenges
                    .ToListAsync();

            Assert.Equal(2, challenges.Count);

            var firstStored =
                Assert.Single(
                    challenges.Where(
                        challenge =>
                            challenge.TokenHash
                            == service.HashChallengeToken(
                                first.ChallengeToken)));

            var secondStored =
                Assert.Single(
                    challenges.Where(
                        challenge =>
                            challenge.TokenHash
                            == service.HashChallengeToken(
                                second.ChallengeToken)));

            Assert.NotNull(
                firstStored.RevokedAtUtc);

            Assert.Null(
                secondStored.RevokedAtUtc);

            Assert.Single(
                challenges.Where(
                    challenge =>
                        challenge.ConsumedAtUtc is null
                        && challenge.RevokedAtUtc is null));

            Assert.Null(
                await service.FindActiveAsync(
                    first.ChallengeToken,
                    first.Purpose));

            Assert.NotNull(
                await service.FindActiveAsync(
                    second.ChallengeToken,
                    second.Purpose));
        }
    }

    [Fact]
    public async Task FindActiveAsync_TokenInvalido_DebeRetornarNull()
    {
        var service = CreateService(
            CreateTestTime(),
            out var dbContext,
            out _);

        await using (dbContext)
        {
            var issued = await service.IssueAsync(
                CreateActiveUser(),
                MfaChallengePurpose.SetupAuthenticator);

            Assert.Null(
                await service.FindActiveAsync(
                    issued.ChallengeToken,
                    MfaChallengePurpose.VerifyAuthenticator));

            Assert.Null(
                await service.FindActiveAsync(
                    "token-inexistente",
                    MfaChallengePurpose.SetupAuthenticator));

            Assert.Null(
                await service.FindActiveAsync(
                    " ",
                    MfaChallengePurpose.SetupAuthenticator));

            Assert.Null(
                await service.FindActiveAsync(
                    new string('a', 513),
                    MfaChallengePurpose.SetupAuthenticator));
        }
    }

    [Fact]
    public async Task ConsumeAsync_DesafioActivo_DebeImpedirReutilizacion()
    {
        var service = CreateService(
            CreateTestTime(),
            out var dbContext,
            out _);

        await using (dbContext)
        {
            var issued = await service.IssueAsync(
                CreateActiveUser(),
                MfaChallengePurpose.VerifyAuthenticator);

            var challenge =
                Assert.IsType<MfaChallenge>(
                    await service.FindActiveAsync(
                        issued.ChallengeToken,
                        issued.Purpose));

            await service.ConsumeAsync(challenge);

            Assert.NotNull(
                challenge.ConsumedAtUtc);

            Assert.Null(
                await service.FindActiveAsync(
                    issued.ChallengeToken,
                    issued.Purpose));

            await Assert.ThrowsAsync<
                InvalidOperationException>(
                () => service.ConsumeAsync(
                    challenge));
        }
    }

    [Fact]
    public async Task RegisterFailedAttemptAsync_DebeIncrementarContador()
    {
        var service = CreateService(
            CreateTestTime(),
            out var dbContext,
            out _);

        await using (dbContext)
        {
            var issued = await service.IssueAsync(
                CreateActiveUser(),
                MfaChallengePurpose.VerifyAuthenticator);

            var challenge =
                Assert.IsType<MfaChallenge>(
                    await service.FindActiveAsync(
                        issued.ChallengeToken,
                        issued.Purpose));

            await service.RegisterFailedAttemptAsync(
                challenge);

            await service.RegisterFailedAttemptAsync(
                challenge);

            Assert.Equal(
                2,
                challenge.FailedAttempts);

            dbContext.ChangeTracker.Clear();

            var stored =
                await dbContext.MfaChallenges
                    .SingleAsync();

            Assert.Equal(
                2,
                stored.FailedAttempts);
        }
    }

    [Fact]
    public async Task FindActiveAsync_DesafioExpirado_DebeRechazar()
    {
        var service = CreateService(
            CreateTestTime(),
            out var dbContext,
            out var timeProvider);

        await using (dbContext)
        {
            var issued = await service.IssueAsync(
                CreateActiveUser(),
                MfaChallengePurpose.VerifyAuthenticator);

            timeProvider.Advance(
                TimeSpan.FromMinutes(6));

            Assert.Null(
                await service.FindActiveAsync(
                    issued.ChallengeToken,
                    issued.Purpose));

            var challenge =
                await dbContext.MfaChallenges
                    .SingleAsync();

            await Assert.ThrowsAsync<
                InvalidOperationException>(
                () => service.ConsumeAsync(
                    challenge));
        }
    }

    [Fact]
    public async Task RevokeAsync_DesafioActivo_DebeInvalidarlo()
    {
        var service = CreateService(
            CreateTestTime(),
            out var dbContext,
            out _);

        await using (dbContext)
        {
            var issued = await service.IssueAsync(
                CreateActiveUser(),
                MfaChallengePurpose.SetupAuthenticator);

            var challenge =
                Assert.IsType<MfaChallenge>(
                    await service.FindActiveAsync(
                        issued.ChallengeToken,
                        issued.Purpose));

            await service.RevokeAsync(challenge);

            Assert.NotNull(
                challenge.RevokedAtUtc);

            await service.RevokeAsync(challenge);

            Assert.Null(
                await service.FindActiveAsync(
                    issued.ChallengeToken,
                    issued.Purpose));
        }
    }

    [Fact]
    public async Task IssueAsync_UsuarioInactivo_DebeRechazar()
    {
        var service = CreateService(
            CreateTestTime(),
            out var dbContext,
            out _);

        await using (dbContext)
        {
            var user = CreateActiveUser();
            user.Activo = false;

            await Assert.ThrowsAsync<
                InvalidOperationException>(
                () => service.IssueAsync(
                    user,
                    MfaChallengePurpose.VerifyAuthenticator));

            Assert.Empty(
                dbContext.ChangeTracker
                    .Entries<MfaChallenge>());
        }
    }

    private static MfaChallengeService CreateService(
        DateTimeOffset now,
        out ApplicationDbContext dbContext,
        out MutableTimeProvider timeProvider)
    {
        var dbContextOptions =
            new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseInMemoryDatabase(
                    $"MfaChallenges-{Guid.NewGuid():N}")
                .Options;

        dbContext =
            new ApplicationDbContext(
                dbContextOptions);

        timeProvider =
            new MutableTimeProvider(now);

        var options =
            new MfaChallengeOptions
            {
                LifetimeMinutes = 5
            };

        return new MfaChallengeService(
            dbContext,
            Options.Create(options),
            timeProvider);
    }

    private static ApplicationUser CreateActiveUser()
    {
        return new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = "ana.lopez",
            Nombres = "Ana",
            Apellidos = "López",
            Activo = true
        };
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