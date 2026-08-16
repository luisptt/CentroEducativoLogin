using System.IdentityModel.Tokens.Jwt;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace CentroEducativo.Identity.Api.Infrastructure.Security.Jwt;

public sealed class JwtBearerOptionsSetup
    : IConfigureNamedOptions<JwtBearerOptions>
{
    private readonly JwtOptions _jwtOptions;

    public JwtBearerOptionsSetup(
        IOptions<JwtOptions> jwtOptions)
    {
        _jwtOptions = jwtOptions.Value;
    }

    public void Configure(
        JwtBearerOptions options)
    {
        Configure(
            JwtBearerDefaults.AuthenticationScheme,
            options);
    }

    public void Configure(
        string? name,
        JwtBearerOptions options)
    {
        if (!string.Equals(
                name,
                JwtBearerDefaults.AuthenticationScheme,
                StringComparison.Ordinal))
        {
            return;
        }

        var signingKeyBytes =
            Convert.FromBase64String(
                _jwtOptions.SigningKey);

        options.MapInboundClaims = false;
        options.SaveToken = false;
        options.IncludeErrorDetails = false;

        options.TokenValidationParameters =
            new TokenValidationParameters
            {
                ValidateIssuerSigningKey = true,
                IssuerSigningKey =
                    new SymmetricSecurityKey(
                        signingKeyBytes),

                ValidateIssuer = true,
                ValidIssuer = _jwtOptions.Issuer,

                ValidateAudience = true,
                ValidAudience = _jwtOptions.Audience,

                ValidateLifetime = true,
                RequireExpirationTime = true,
                RequireSignedTokens = true,

                ValidAlgorithms =
                    new[]
                    {
                        SecurityAlgorithms.HmacSha512
                    },

                ClockSkew = TimeSpan.FromSeconds(30),

                NameClaimType =
                    JwtRegisteredClaimNames.Name,

                RoleClaimType = "role"
            };
    }
}