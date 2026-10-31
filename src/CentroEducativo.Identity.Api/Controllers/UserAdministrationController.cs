using System.Security.Claims;
using CentroEducativo.Identity.Api.Application.Abstractions.Identity;
using CentroEducativo.Identity.Api.Application.Users;
using CentroEducativo.Identity.Api.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CentroEducativo.Identity.Api.Controllers;

[ApiController]
[Authorize(Roles = ApplicationRoles.Administrator)]
[Route("api/users")]
public sealed class UserAdministrationController
    : ControllerBase
{
    private readonly IUserAdministrationService
        _userAdministrationService;

    public UserAdministrationController(
        IUserAdministrationService userAdministrationService)
    {
        _userAdministrationService =
            userAdministrationService;
    }

    [HttpDelete("{usuarioId:guid}")]
    [ProducesResponseType(
        StatusCodes.Status200OK)]
    [ProducesResponseType(
        StatusCodes.Status400BadRequest)]
    [ProducesResponseType(
        StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(
        StatusCodes.Status403Forbidden)]
    [ProducesResponseType(
        StatusCodes.Status404NotFound)]
    [ProducesResponseType(
        StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Deactivate(
        Guid usuarioId,
        CancellationToken cancellationToken)
    {
        string? actorUserIdText =
            User.FindFirstValue(
                ClaimTypes.NameIdentifier)
            ?? User.FindFirstValue("sub");

        if (!Guid.TryParse(
                actorUserIdText,
                out Guid actorUserId))
        {
            return Unauthorized();
        }

        string? actorRole =
            User.FindFirstValue("role")
            ?? User.FindFirstValue(
                ClaimTypes.Role);

        if (string.IsNullOrWhiteSpace(actorRole))
        {
            return Unauthorized();
        }

        string actorUserName =
            User.Identity?.Name
            ?? User.FindFirstValue("name")
            ?? User.FindFirstValue(
                ClaimTypes.Name)
            ?? actorUserId.ToString();

        string correlationId =
            HttpContext.TraceIdentifier;

        var result =
            await _userAdministrationService
                .DeactivateAsync(
                    new DeactivateUserCommand(
                        usuarioId,
                        actorUserId,
                        actorUserName,
                        actorRole,
                        correlationId),
                    cancellationToken);

        if (result.Succeeded)
        {
            return Ok(
                new
                {
                    user = result.User
                });
        }

        var error =
            result.Errors.First();

        return error.Code switch
        {
            "Actor.Invalid" =>
                Unauthorized(error),

            "Actor.RoleForbidden" =>
                StatusCode(
                    StatusCodes.Status403Forbidden,
                    error),

            "User.NotFound" =>
                NotFound(error),

            "User.SelfDeactivateForbidden"
                or
            "User.AlreadyInactive" =>
                Conflict(error),

            _ =>
                BadRequest(error)
        };
    }
}
