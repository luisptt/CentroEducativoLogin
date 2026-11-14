using System.Security.Claims;
using CentroEducativo.Identity.Api.Application.Abstractions.Academic;
using CentroEducativo.Identity.Api.Contracts.Academic;
using CentroEducativo.Identity.Api.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CentroEducativo.Identity.Api.Controllers;

[ApiController]
[Authorize(Roles = ApplicationRoles.Director)]
[Route("api/academic/schedule-drafts")]
public sealed class AcademicScheduleDraftManagementController
    : ControllerBase
{
    private readonly IAcademicScheduleDraftManagementService _service;

    public AcademicScheduleDraftManagementController(
        IAcademicScheduleDraftManagementService service)
    {
        _service = service;
    }

    [HttpPost("groups/{groupId:long}")]
    public async Task<IActionResult> CreateDraft(
        long groupId,
        [FromBody] CreateAcademicScheduleDraftRequest? request,
        CancellationToken cancellationToken)
    {
        if (!User.HasClaim("amr", "mfa"))
        {
            return Forbid();
        }

        var actorText =
            User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? User.FindFirstValue("sub");

        if (!Guid.TryParse(actorText, out var actorUserId))
        {
            return Unauthorized();
        }

        if (request is null)
        {
            return BadRequest(new
            {
                code = "Draft.InvalidRequest",
                message = "Debe seleccionar una plantilla."
            });
        }

        var result = await _service.EnsureDraftAsync(
            groupId,
            request.PlantillaHorarioId,
            actorUserId,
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
                "Group.NotFound" => NotFound(error),
                "Draft.TemplateMismatch" => Conflict(error),
                "Draft.Conflict" => Conflict(error),
                _ => BadRequest(error)
            };
        }

        if (result.Created)
        {
            return StatusCode(
                StatusCodes.Status201Created,
                result.Draft);
        }

        return Ok(result.Draft);
    }
}