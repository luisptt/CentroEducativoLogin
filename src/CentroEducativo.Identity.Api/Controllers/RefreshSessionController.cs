
using CentroEducativo.Identity.Api.Application.Abstractions.Authentication;
using CentroEducativo.Identity.Api.Application.Security;
using CentroEducativo.Identity.Api.Infrastructure.Security.Jwt;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Hosting;

namespace CentroEducativo.Identity.Api.Controllers;

[ApiController]
[AllowAnonymous]
[Route("api/authentication/session")]
[Produces("application/json")]
[ResponseCache(
    Location = ResponseCacheLocation.None,
    NoStore = true)]
public sealed class RefreshSessionController : ControllerBase
{
    private readonly IRefreshSessionService _sessions;
    private readonly IHostEnvironment _environment;
    private readonly IConfiguration _configuration;

    public RefreshSessionController(
        IRefreshSessionService sessions,
        IHostEnvironment environment,
        IConfiguration configuration)
    {
        _sessions = sessions;
        _environment = environment;
        _configuration = configuration;
    }

    [HttpPost("refresh")]
    [EnableRateLimiting(RateLimitPolicyNames.SessionRefresh)]
    public async Task<ActionResult<RestoredSessionResponse>>
        RefreshAsync(CancellationToken cancellationToken)
    {
        Response.Headers["Cache-Control"] = "no-store";

        if (!IsTrustedBrowserRequest())
        {
            return StatusCode(StatusCodes.Status403Forbidden);
        }

        if (!RefreshSessionCookie.CanUse(
            HttpContext, _environment))
        {
            return StatusCode(
                StatusCodes.Status503ServiceUnavailable);
        }

        var refreshToken =
            RefreshSessionCookie.Read(Request);

        if (refreshToken is null)
        {
            return Unauthorized();
        }

        var issued = await _sessions.RenewAsync(
            refreshToken,
            cancellationToken);

        if (issued is null)
        {
            RefreshSessionCookie.Clear(HttpContext);
            return Unauthorized();
        }

        RefreshSessionCookie.Write(
            HttpContext,
            _environment,
            issued.RefreshToken,
            issued.RefreshTokenExpiresAtUtc);

        return Ok(new RestoredSessionResponse(
            "Bearer",
            issued.AccessToken,
            issued.AccessTokenExpiresAtUtc));
    }

    [HttpPost("logout")]
    [EnableRateLimiting(RateLimitPolicyNames.SessionLogout)]
    public async Task<IActionResult> LogoutAsync(
        CancellationToken cancellationToken)
    {
        Response.Headers["Cache-Control"] = "no-store";

        if (!IsTrustedBrowserRequest())
        {
            return StatusCode(StatusCodes.Status403Forbidden);
        }

        if (!RefreshSessionCookie.CanUse(
            HttpContext, _environment))
        {
            return StatusCode(
                StatusCodes.Status503ServiceUnavailable);
        }

        var refreshToken =
            RefreshSessionCookie.Read(Request);

        if (refreshToken is not null)
        {
            await _sessions.RevokeAsync(
                refreshToken,
                cancellationToken);
        }

        RefreshSessionCookie.Clear(HttpContext);

        return NoContent();
    }

    private bool IsTrustedBrowserRequest()
    {
        var configuredOrigin =
            _configuration["Session:AllowedBrowserOrigin"];

        var requestOrigin =
            Request.Headers["Origin"].ToString();

        var requestMarker =
            Request.Headers["X-Centro-Session-Request"]
                .ToString();

        return !string.IsNullOrWhiteSpace(configuredOrigin)
            && string.Equals(
                requestOrigin,
                configuredOrigin,
                StringComparison.Ordinal)
            && requestMarker == "1";
    }
}

public sealed record RestoredSessionResponse(
    string TokenType,
    string AccessToken,
    DateTimeOffset AccessTokenExpiresAtUtc);
