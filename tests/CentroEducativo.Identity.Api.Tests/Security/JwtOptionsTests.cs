using System.IdentityModel.Tokens.Jwt;
using CentroEducativo.Identity.Api.Infrastructure.Security.Jwt;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace CentroEducativo.Identity.Api.Tests.Security;

public sealed class JwtOptionsTests
{
    [Fact]
    public void Validate_ConfiguracionValida_DebeAceptar()
    {
        var validator = new JwtOptionsValidator();

        var result = validator.Validate(
            Options.DefaultName,
            CreateValidOptions());

        Assert.True(result.Succeeded);
    }

    [Fact]
    public void Validate_EmisorYAudienciaVacios_DebeRechazar()
    {
        var options = CreateValidOptions();
        options.Issuer = string.Empty;
        options.Audience = " ";

        var validator = new JwtOptionsValidator();

        var result = validator.Validate(
            Options.DefaultName,
            options);

        Assert.True(result.Failed);

        Assert.Contains(
            result.Failures!,
            failure => failure.Contains(
                "Jwt:Issuer",
                StringComparison.Ordinal));

        Assert.Contains(
            result.Failures!,
            failure => failure.Contains(
                "Jwt:Audience",
                StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_ClaveNoEsBase64_DebeRechazar()
    {
        var options = CreateValidOptions();
        options.SigningKey = "esto-no-es-base64";

        var validator = new JwtOptionsValidator();

        var result = validator.Validate(
            Options.DefaultName,
            options);

        Assert.True(result.Failed);

        Assert.Contains(
            result.Failures!,
            failure => failure.Contains(
                "Base64",
                StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_ClaveDemasiadoCorta_DebeRechazar()
    {
        var options = CreateValidOptions();

        options.SigningKey =
            Convert.ToBase64String(
                new byte[32]);

        var validator = new JwtOptionsValidator();

        var result = validator.Validate(
            Options.DefaultName,
            options);

        Assert.True(result.Failed);

        Assert.Contains(
            result.Failures!,
            failure => failure.Contains(
                "64",
                StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_DuracionesFueraDeRango_DebeRechazar()
    {
        var options = CreateValidOptions();
        options.AccessTokenMinutes = 4;
        options.RefreshTokenDays = 31;

        var validator = new JwtOptionsValidator();

        var result = validator.Validate(
            Options.DefaultName,
            options);

        Assert.True(result.Failed);

        Assert.Contains(
            result.Failures!,
            failure => failure.Contains(
                "AccessTokenMinutes",
                StringComparison.Ordinal));

        Assert.Contains(
            result.Failures!,
            failure => failure.Contains(
                "RefreshTokenDays",
                StringComparison.Ordinal));
    }

    [Fact]
    public void Configure_Bearer_DebeAplicarValidacionEstricta()
    {
        var jwtOptions = CreateValidOptions();

        var setup = new JwtBearerOptionsSetup(
            Options.Create(jwtOptions));

        var bearerOptions = new JwtBearerOptions();

        setup.Configure(
            JwtBearerDefaults.AuthenticationScheme,
            bearerOptions);

        Assert.False(bearerOptions.MapInboundClaims);
        Assert.False(bearerOptions.SaveToken);
        Assert.False(bearerOptions.IncludeErrorDetails);

        var validation =
            bearerOptions.TokenValidationParameters;

        Assert.True(validation.ValidateIssuerSigningKey);
        Assert.True(validation.ValidateIssuer);
        Assert.True(validation.ValidateAudience);
        Assert.True(validation.ValidateLifetime);
        Assert.True(validation.RequireExpirationTime);
        Assert.True(validation.RequireSignedTokens);

        Assert.Equal(
            jwtOptions.Issuer,
            validation.ValidIssuer);

        Assert.Equal(
            jwtOptions.Audience,
            validation.ValidAudience);

        Assert.Equal(
            TimeSpan.FromSeconds(30),
            validation.ClockSkew);

        Assert.Equal(
            JwtRegisteredClaimNames.Name,
            validation.NameClaimType);

        Assert.Equal(
            "role",
            validation.RoleClaimType);

        Assert.NotNull(validation.ValidAlgorithms);

        Assert.Contains(
            SecurityAlgorithms.HmacSha512,
            validation.ValidAlgorithms);

        var signingKey =
            Assert.IsType<SymmetricSecurityKey>(
                validation.IssuerSigningKey);

        Assert.Equal(512, signingKey.KeySize);
    }

    private static JwtOptions CreateValidOptions()
    {
        return new JwtOptions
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
    }
}