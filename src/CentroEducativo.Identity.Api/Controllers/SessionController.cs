using System.Security.Claims;
using CentroEducativo.Identity.Api.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CentroEducativo.Identity.Api.Controllers;

[ApiController]
[Route("api/session")]
[ResponseCache(
    Location = ResponseCacheLocation.None,
    NoStore = true)]
public sealed class SessionController : ControllerBase
{
    [Authorize]
    [HttpGet]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public IActionResult GetCurrentSession()
    {
        var userId =
            User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? User.FindFirstValue("sub");

        var userName =
            User.Identity?.Name
            ?? User.FindFirstValue(ClaimTypes.Name)
            ?? User.FindFirstValue("name");

        var roles = User.Claims
            .Where(claim =>
                claim.Type == ClaimTypes.Role
                || claim.Type == "role")
            .Select(claim => claim.Value)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(role => role)
            .ToArray();

        var authenticationMethods = User.Claims
            .Where(claim => claim.Type == "amr")
            .Select(claim => claim.Value)
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        return Ok(new
        {
            authenticated =
                User.Identity?.IsAuthenticated == true,
            userId,
            userName,
            roles,
            authenticationMethods,
            correlationId = HttpContext.TraceIdentifier
        });
    }

    [Authorize(
        Roles = ApplicationRoles.Administrator)]
    [HttpGet("administrator")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public IActionResult GetAdministratorAccess()
    {
        return Ok(new
        {
            status = "authorized",
            requiredRole =
                ApplicationRoles.Administrator,
            userName =
                User.Identity?.Name
                ?? User.FindFirstValue("name"),
            correlationId = HttpContext.TraceIdentifier
        });
    }
}