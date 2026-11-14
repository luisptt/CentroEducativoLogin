using System.Security.Claims;
using CentroEducativo.Identity.Api.Application.Abstractions.Academic;
using CentroEducativo.Identity.Api.Application.Academic;
using CentroEducativo.Identity.Api.Contracts.Academic;
using CentroEducativo.Identity.Api.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CentroEducativo.Identity.Api.Controllers;

[ApiController]
[Authorize(Roles = ApplicationRoles.Director)]
[Route("api/academic/group-management")]
public sealed class AcademicGroupManagementController
    : ControllerBase
{
    private readonly IAcademicGroupManagementService _service;

    public AcademicGroupManagementController(
        IAcademicGroupManagementService service)
    {
        _service = service;
    }

    [HttpGet("catalogs")]
    public async Task<IActionResult> GetCatalogs(
        CancellationToken cancellationToken)
    {
        if (!User.HasClaim("amr", "mfa"))
        {
            return Forbid();
        }

        return Ok(
            await _service.GetCatalogsAsync(cancellationToken));
    }

    [HttpPost]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CreateGroup(
        [FromBody] CreateAcademicGroupRequest? request,
        CancellationToken cancellationToken)
    {
        if (!User.HasClaim("amr", "mfa"))
        {
            return Forbid();
        }

        var userIdText =
            User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? User.FindFirstValue("sub");

        if (!Guid.TryParse(userIdText, out var actorUserId))
        {
            return Unauthorized();
        }

        if (request is null)
        {
            return BadRequest(new
            {
                code = "Group.InvalidRequest",
                message = "Debe proporcionar los datos de la clase."
            });
        }

        var result = await _service.CreateAsync(
            new CreateAcademicGroupCommand(
                request.CicloEscolarId,
                request.GradoId,
                request.SeccionId,
                request.Cupo,
                actorUserId),
            cancellationToken);

        if (!result.Succeeded)
        {
            var error = new
            {
                code = result.ErrorCode,
                message = result.ErrorMessage
            };

            return result.ErrorCode switch
            {
                "Group.AlreadyExists" => Conflict(error),
                "Group.CatalogNotFound" => NotFound(error),
                _ => BadRequest(error)
            };
        }

        return StatusCode(
            StatusCodes.Status201Created,
            result.Group);
    }
}