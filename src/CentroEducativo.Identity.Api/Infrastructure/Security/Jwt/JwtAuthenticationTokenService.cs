using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using CentroEducativo.Identity.Api.Application.Abstractions.Authentication;
using CentroEducativo.Identity.Api.Application.Authentication;
using CentroEducativo.Identity.Api.Domain.Entities;
using CentroEducativo.Identity.Api.Infrastructure.Persistence;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace CentroEducativo.Identity.Api.Infrastructure.Security.Jwt;

public sealed class JwtAuthenticationTokenService
    : IAuthenticationTokenService
{
    private const int RefreshTokenSizeBytes = 64;
    private const int MaximumRefreshTokenLength = 512;

    private readonly ApplicationDbContext _dbContext;
    private readonly JwtOptions _jwtOptions;
    private readonly TimeProvider _timeProvider;
    private readonly SigningCredentials _signingCredentials;

    public JwtAuthenticationTokenService(
        ApplicationDbContext dbContext,
        IOptions<JwtOptions> jwtOptions,
        TimeProvider timeProvider)
    {
        _dbContext = dbContext;
        _jwtOptions = jwtOptions.Value;
        _timeProvider = timeProvider;

        var signingKeyBytes =
            Convert.FromBase64String(
                _jwtOptions.SigningKey);

        _signingCredentials =
            new SigningCredentials(
                new SymmetricSecurityKey(
                    signingKeyBytes),
                SecurityAlgorithms.HmacSha512);
    }

    public IssuedTokenPair Issue(
        ApplicationUser user,
        IEnumerable<string> roles,
        bool mfaVerified)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(roles);

        if (user.Id == Guid.Empty)
        {
            throw new ArgumentException(
                "El usuario debe tener un identificador.",
                nameof(user));
        }

        if (string.IsNullOrWhiteSpace(user.UserName))
        {
            throw new ArgumentException(
                "El usuario debe tener un nombre de usuario.",
                nameof(user));
        }

        if (!user.Activo)
        {
            throw new InvalidOperationException(
                "No se pueden emitir tokens para un usuario inactivo.");
        }

        if (!mfaVerified)
        {
            throw new InvalidOperationException(
                "MFA debe estar verificado antes de emitir tokens.");
        }

        var normalizedRoles = roles
            .Where(role => !string.IsNullOrWhiteSpace(role))
            .Select(role => role.Trim())
            .Distinct(StringComparer.Ordinal)
            .OrderBy(role => role, StringComparer.Ordinal)
            .ToArray();

        if (normalizedRoles.Length == 0)
        {
            throw new InvalidOperationException(
                "El usuario debe tener al menos un rol.");
        }

        var now = _timeProvider.GetUtcNow();

        var accessTokenExpiresAtUtc =
            now.AddMinutes(
                _jwtOptions.AccessTokenMinutes);

        var refreshTokenExpiresAtUtc =
            now.AddDays(
                _jwtOptions.RefreshTokenDays);

        var refreshTokenId = Guid.NewGuid();
        var rawRefreshToken = GenerateRefreshToken();
        var refreshTokenHash =
            HashRefreshToken(rawRefreshToken);

        var claims = new List<Claim>
        {
            new(
                JwtRegisteredClaimNames.Sub,
                user.Id.ToString()),

            new(
                JwtRegisteredClaimNames.Name,
                user.UserName),

            new(
                JwtRegisteredClaimNames.Jti,
                Guid.NewGuid().ToString("N")),

            new(
                JwtRegisteredClaimNames.Iat,
                now.ToUnixTimeSeconds().ToString(
                    CultureInfo.InvariantCulture),
                ClaimValueTypes.Integer64),

            new(
                "auth_time",
                now.ToUnixTimeSeconds().ToString(
                    CultureInfo.InvariantCulture),
                ClaimValueTypes.Integer64),

            new("amr", "mfa")
        };

        claims.AddRange(
            normalizedRoles.Select(
                role => new Claim("role", role)));

        var jwt = new JwtSecurityToken(
            issuer: _jwtOptions.Issuer,
            audience: _jwtOptions.Audience,
            claims: claims,
            notBefore: now.UtcDateTime,
            expires: accessTokenExpiresAtUtc.UtcDateTime,
            signingCredentials: _signingCredentials);

        var accessToken =
            new JwtSecurityTokenHandler()
                .WriteToken(jwt);

        _dbContext.Set<RefreshToken>().Add(
            new RefreshToken
            {
                Id = refreshTokenId,
                UserId = user.Id,
                TokenHash = refreshTokenHash,
                CreatedAtUtc = now,
                ExpiresAtUtc =
                    refreshTokenExpiresAtUtc,
                User = user
            });

        return new IssuedTokenPair(
            AccessToken: accessToken,
            AccessTokenExpiresAtUtc:
                accessTokenExpiresAtUtc,
            RefreshToken: rawRefreshToken,
            RefreshTokenId: refreshTokenId,
            RefreshTokenExpiresAtUtc:
                refreshTokenExpiresAtUtc);
    }

    public string HashRefreshToken(
        string refreshToken)
    {
        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            throw new ArgumentException(
                "El refresh token es obligatorio.",
                nameof(refreshToken));
        }

        if (refreshToken.Length
            > MaximumRefreshTokenLength)
        {
            throw new ArgumentException(
                "El refresh token supera la longitud permitida.",
                nameof(refreshToken));
        }

        var tokenBytes =
            Encoding.UTF8.GetBytes(refreshToken);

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

    private static string GenerateRefreshToken()
    {
        var randomBytes =
            RandomNumberGenerator.GetBytes(
                RefreshTokenSizeBytes);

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