using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;

namespace CentroEducativo.Identity.Api.Infrastructure.Security.Jwt;

public static class JwtServiceCollectionExtensions
{
    public static IServiceCollection AddJwtAuthentication(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services
            .AddOptions<JwtOptions>()
            .Bind(
                configuration.GetSection(
                    JwtOptions.SectionName))
            .ValidateOnStart();

        services.AddSingleton<
            IValidateOptions<JwtOptions>,
            JwtOptionsValidator>();

        services.AddSingleton<
            IConfigureOptions<JwtBearerOptions>,
            JwtBearerOptionsSetup>();

        services
            .AddAuthentication(
                options =>
                {
                    options.DefaultAuthenticateScheme =
                        JwtBearerDefaults
                            .AuthenticationScheme;

                    options.DefaultChallengeScheme =
                        JwtBearerDefaults
                            .AuthenticationScheme;

                    options.DefaultForbidScheme =
                        JwtBearerDefaults
                            .AuthenticationScheme;
                })
            .AddJwtBearer();

        return services;
    }
}