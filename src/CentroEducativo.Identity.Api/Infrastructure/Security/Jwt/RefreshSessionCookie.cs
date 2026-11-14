
using System.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;

namespace CentroEducativo.Identity.Api.Infrastructure.Security.Jwt;

public static class RefreshSessionCookie
{
    public const string Name = "centro_educativo_refresh";

    private const string CookiePath =
        "/api/authentication";

    public static bool CanUse(
        HttpContext context,
        IHostEnvironment environment)
    {
        // En producción se exige HTTPS.
        if (context.Request.IsHttps)
        {
            return true;
        }

        // Excepción exclusiva para desarrollo local.
        var remoteAddress =
            context.Connection.RemoteIpAddress;

        var host = context.Request.Host.Host;

        return environment.IsDevelopment()
            && remoteAddress is not null
            && IPAddress.IsLoopback(remoteAddress)
            && (
                host == "localhost"
                || host == "127.0.0.1"
            );
    }

    public static void Write(
        HttpContext context,
        IHostEnvironment environment,
        string refreshToken,
        DateTimeOffset expiresAtUtc)
    {
        if (!CanUse(context, environment))
        {
            throw new InvalidOperationException(
                "La renovación de sesión requiere HTTPS."
            );
        }

        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            throw new ArgumentException(
                "El token de renovación es obligatorio.",
                nameof(refreshToken));
        }

        var remaining =
            expiresAtUtc - DateTimeOffset.UtcNow;

        if (remaining <= TimeSpan.Zero)
        {
            throw new InvalidOperationException(
                "El token de renovación ya expiró.");
        }

        context.Response.Cookies.Append(
            Name,
            refreshToken,
            new CookieOptions
            {
                HttpOnly = true,

                Secure = context.Request.IsHttps,

                SameSite = SameSiteMode.Strict,

                Path = CookiePath,

                Expires = expiresAtUtc,

                MaxAge = remaining,

                IsEssential = true
            });
    }

    public static string? Read(HttpRequest request)
    {
        return request.Cookies.TryGetValue(
            Name,
            out var token)
            && !string.IsNullOrWhiteSpace(token)
                ? token
                : null;
    }

    public static void Clear(HttpContext context)
    {
        context.Response.Cookies.Delete(
            Name,
            new CookieOptions
            {
                HttpOnly = true,
                Secure = context.Request.IsHttps,
                SameSite = SameSiteMode.Strict,
                Path = CookiePath
            });
    }
}
