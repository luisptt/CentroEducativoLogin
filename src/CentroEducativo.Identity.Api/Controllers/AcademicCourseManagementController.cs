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
[Route("api/academic/course-management")]
public sealed class AcademicCourseManagementController
    : ControllerBase
{
    private readonly IAcademicCourseManagementService _service;

    public AcademicCourseManagementController(
        IAcademicCourseManagementService service)
    {
        _service = service;
    }

    [HttpGet("groups/{groupId:long}/catalog")]
    public async Task<IActionResult> GetCatalog(
        long groupId,
        CancellationToken cancellationToken)
    {
        if (!User.HasClaim("amr", "mfa"))
        {
            return Forbid();
        }

        var catalog = await _service.GetCatalogAsync(
            groupId,
            cancellationToken);

        if (catalog is null)
        {
            return NotFound(new
            {
                code = "Group.NotFound",
                message = "No se encontro la clase."
            });
        }

        return Ok(catalog);
    }

    [HttpPost("groups/{groupId:long}/offers")]
    public async Task<IActionResult> AssignExisting(
        long groupId,
        [FromBody] AssignAcademicCourseRequest? request,
        CancellationToken cancellationToken)
    {
        if (!User.HasClaim("amr", "mfa"))
        {
            return Forbid();
        }

        if (!TryGetActor(out var actorUserId))
        {
            return Unauthorized();
        }

        if (request is null)
        {
            return BadRequest(new
            {
                code = "Course.InvalidRequest",
                message = "Debe proporcionar los datos del curso."
            });
        }

        var result = await _service.AssignExistingAsync(
            groupId,
            request.CursoId,
            request.PeriodosSemanalesEsperados,
            actorUserId,
            cancellationToken);

        return BuildResult(result);
    }

    [HttpPost("groups/{groupId:long}/courses")]
    public async Task<IActionResult> CreateAndAssign(
        long groupId,
        [FromBody] CreateAndAssignAcademicCourseRequest? request,
        CancellationToken cancellationToken)
    {
        if (!User.HasClaim("amr", "mfa"))
        {
            return Forbid();
        }

        if (!TryGetActor(out var actorUserId))
        {
            return Unauthorized();
        }

        if (request is null)
        {
            return BadRequest(new
            {
                code = "Course.InvalidRequest",
                message = "Debe proporcionar los datos del curso."
            });
        }

        var result = await _service.CreateAndAssignAsync(
            groupId,
            request.Codigo,
            request.Nombre,
            request.PeriodosSemanalesEsperados,
            actorUserId,
            cancellationToken);

        return BuildResult(result);
    }

    private bool TryGetActor(out Guid actorUserId)
    {
        var userIdText =
            User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? User.FindFirstValue("sub");

        return Guid.TryParse(
            userIdText,
            out actorUserId);
    }

    private IActionResult BuildResult(
        AcademicCourseOfferResult result)
    {
        if (result.Succeeded)
        {
            return StatusCode(
                StatusCodes.Status201Created,
                result.Oferta);
        }

        var error = new
        {
            code = result.ErrorCode,
            message = result.ErrorMessage
        };

        return result.ErrorCode switch
        {
            "Group.NotFound" => NotFound(error),
            "Course.NotFound" => NotFound(error),
            "Course.AlreadyExists" => Conflict(error),
            "Offer.AlreadyExists" => Conflict(error),
            "Course.Conflict" => Conflict(error),
            _ => BadRequest(error)
        };
    }
}