using System.IdentityModel.Tokens.Jwt;
using System.Security.Cryptography;
using CentroEducativo.Identity.Api.Domain.Constants;
using CentroEducativo.Identity.Api.Domain.Entities;
using CentroEducativo.Identity.Api.Infrastructure.Persistence;
using CentroEducativo.Identity.Api.Infrastructure.Security.Jwt;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace CentroEducativo.Identity.Api.Tests.Security;

public sealed class JwtAuthenticationTokenServiceTests
{
    [Fact]
    public void Issue_DatosValidos_DebeCrearTokensSeguros()
    {
        var now = DateTimeOffset.UtcNow;

        var service = CreateService(
            now,
            out var dbContext,
            out var jwtOptions);

        using (dbContext)
        {
            var user = CreateActiveUser();

            var issued = service.Issue(
                user,
                new[]
                {
                    ApplicationRoles.Teacher,
                    ApplicationRoles.Administrator
                },
                mfaVerified: true);

            Assert.False(
                string.IsNullOrWhiteSpace(
                    issued.AccessToken));

            Assert.Matches(
                "^[A-Za-z0-9_-]+$",
                issued.RefreshToken);

            Assert.Equal(
                now.AddMinutes(
                    jwtOptions.AccessTokenMinutes),
                issued.AccessTokenExpiresAtUtc);

            Assert.Equal(
                now.AddDays(
                    jwtOptions.RefreshTokenDays),
                issued.RefreshTokenExpiresAtUtc);

            ValidateAccessToken(
                issued.AccessToken,
                jwtOptions,
                user);

            var entry = Assert.Single(
                dbContext.ChangeTracker
                    .Entries<RefreshToken>());

            Assert.Equal(
                EntityState.Added,
                entry.State);

            var storedToken = entry.Entity;

            Assert.Equal(
                issued.RefreshTokenId,
                storedToken.Id);

            Assert.Equal(
                user.Id,
                storedToken.UserId);

            Assert.Equal(
                now,
                storedToken.CreatedAtUtc);

            Assert.Equal(
                issued.RefreshTokenExpiresAtUtc,
                storedToken.ExpiresAtUtc);

            Assert.Null(storedToken.RevokedAtUtc);
            Assert.Null(storedToken.ReplacedByTokenId);

            Assert.NotEqual(
                issued.RefreshToken,
                storedToken.TokenHash);

            Assert.Equal(
                service.HashRefreshToken(
                    issued.RefreshToken),
                storedToken.TokenHash);

            Assert.Matches(
                "^[0-9A-F]{64}$",
                storedToken.TokenHash);
        }
    }

    [Fact]
    public void Issue_DosVeces_DebeGenerarTokensDiferentes()
    {
        var service = CreateService(
            DateTimeOffset.UtcNow,
            out var dbContext,
            out _);

        using (dbContext)
        {
            var user = CreateActiveUser();

            var first = service.Issue(
                user,
                new[] { ApplicationRoles.Teacher },
                mfaVerified: true);

            var second = service.Issue(
                user,
                new[] { ApplicationRoles.Teacher },
                mfaVerified: true);

            Assert.NotEqual(
                first.AccessToken,
                second.AccessToken);

            Assert.NotEqual(
                first.RefreshToken,
                second.RefreshToken);

            Assert.NotEqual(
                service.HashRefreshToken(
                    first.RefreshToken),
                service.HashRefreshToken(
                    second.RefreshToken));

            Assert.Equal(
                2,
                dbContext.ChangeTracker
                    .Entries<RefreshToken>()
                    .Count());
        }
    }

    [Fact]
    public void HashRefreshToken_MismoValor_DebeSerDeterminista()
    {
        var service = CreateService(
            DateTimeOffset.UtcNow,
            out var dbContext,
            out _);

        using (dbContext)
        {
            const string token =
                "refresh-token-de-prueba";

            var first = service.HashRefreshToken(token);
            var second = service.HashRefreshToken(token);

            Assert.Equal(first, second);
            Assert.Equal(64, first.Length);
            Assert.Matches("^[0-9A-F]{64}$", first);
        }
    }

    [Fact]
    public void Issue_SinMfa_DebeRechazar()
    {
        var service = CreateService(
            DateTimeOffset.UtcNow,
            out var dbContext,
            out _);

        using (dbContext)
        {
            Assert.Throws<InvalidOperationException>(
                () => service.Issue(
                    CreateActiveUser(),
                    new[] { ApplicationRoles.Teacher },
                    mfaVerified: false));

            Assert.Empty(
                dbContext.ChangeTracker
                    .Entries<RefreshToken>());
        }
    }

    [Fact]
    public void Issue_UsuarioInactivo_DebeRechazar()
    {
        var service = CreateService(
            DateTimeOffset.UtcNow,
            out var dbContext,
            out _);

        using (dbContext)
        {
            var user = CreateActiveUser();
            user.Activo = false;

            Assert.Throws<InvalidOperationException>(
                () => service.Issue(
                    user,
                    new[] { ApplicationRoles.Teacher },
                    mfaVerified: true));

            Assert.Empty(
                dbContext.ChangeTracker
                    .Entries<RefreshToken>());
        }
    }

    [Fact]
    public void Issue_SinRoles_DebeRechazar()
    {
        var service = CreateService(
            DateTimeOffset.UtcNow,
            out var dbContext,
            out _);

        using (dbContext)
        {
            Assert.Throws<InvalidOperationException>(
                () => service.Issue(
                    CreateActiveUser(),
                    Array.Empty<string>(),
                    mfaVerified: true));

            Assert.Empty(
                dbContext.ChangeTracker
                    .Entries<RefreshToken>());
        }
    }

    private static JwtAuthenticationTokenService
        CreateService(
            DateTimeOffset now,
            out ApplicationDbContext dbContext,
            out JwtOptions jwtOptions)
    {
        var dbContextOptions =
            new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseInMemoryDatabase(
                    $"JwtTokens-{Guid.NewGuid():N}")
                .Options;

        dbContext =
            new ApplicationDbContext(dbContextOptions);

        jwtOptions = new JwtOptions
        {
            Issuer = "CentroEducativo.Identity.Api",
            Audience = "CentroEducativo.Angular",
            SigningKey = Convert.ToBase64String(
                Enumerable.Repeat(
                        (byte)0x5A,
                        64)
                    .ToArray()),
            AccessTokenMinutes = 10,
            RefreshTokenDays = 7
        };

        return new JwtAuthenticationTokenService(
            dbContext,
            Options.Create(jwtOptions),
            new FixedTimeProvider(now));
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

    private static void ValidateAccessToken(
        string accessToken,
        JwtOptions jwtOptions,
        ApplicationUser user)
    {
        var keyBytes =
            Convert.FromBase64String(
                jwtOptions.SigningKey);

        try
        {
            var validationParameters =
                new TokenValidationParameters
                {
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey =
                        new SymmetricSecurityKey(
                            keyBytes),

                    ValidateIssuer = true,
                    ValidIssuer = jwtOptions.Issuer,

                    ValidateAudience = true,
                    ValidAudience = jwtOptions.Audience,

                    ValidateLifetime = true,
                    RequireExpirationTime = true,
                    RequireSignedTokens = true,

                    ValidAlgorithms =
                        new[]
                        {
                            SecurityAlgorithms.HmacSha512
                        },

                    ClockSkew = TimeSpan.Zero,

                    NameClaimType =
                        JwtRegisteredClaimNames.Name,

                    RoleClaimType = "role"
                };

            var handler =
                new JwtSecurityTokenHandler
                {
                    MapInboundClaims = false
                };

            var principal = handler.ValidateToken(
                accessToken,
                validationParameters,
                out var validatedToken);

            var jwt =
                Assert.IsType<JwtSecurityToken>(
                    validatedToken);

            Assert.Equal(
                SecurityAlgorithms.HmacSha512,
                jwt.Header.Alg);

            Assert.Equal(
                user.Id.ToString(),
                principal.FindFirst(
                    JwtRegisteredClaimNames.Sub)
                    ?.Value);

            Assert.Equal(
                user.UserName,
                principal.Identity?.Name);

            Assert.Equal(
                "mfa",
                principal.FindFirst("amr")?.Value);

            Assert.True(
                principal.IsInRole(
                    ApplicationRoles.Teacher));

            Assert.True(
                principal.IsInRole(
                    ApplicationRoles.Administrator));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(
                keyBytes);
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