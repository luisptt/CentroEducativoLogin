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
[Route("api/academic/schedule-drafts/{scheduleId:long}/slots")]
public sealed class AcademicScheduleSlotsController : ControllerBase
{
    private readonly IAcademicScheduleSlotService _service;

    public AcademicScheduleSlotsController(
        IAcademicScheduleSlotService service)
    {
        _service = service;
    }

    [HttpPut]
    public async Task<IActionResult> Save(
        long scheduleId,
        [FromBody] SaveAcademicScheduleSlotRequest? request,
        CancellationToken cancellationToken)
    {
        if (!TryGetActor(out var actor))
        {
            return User.HasClaim("amr", "mfa")
                ? Unauthorized()
                : Forbid();
        }

        if (request is null)
        {
            return BadRequest(new
            {
                code = "Slot.Invalid",
                message = "Los datos del período son obligatorios."
            });
        }

        var result = await _service.ChangeAsync(
            scheduleId,
            request.DiaSemana,
            request.BloqueHorarioId,
            request.OfertaCursoId,
            actor,
            cancellationToken);

        return Respond(result);
    }

    [HttpDelete]
    public async Task<IActionResult> Remove(
        long scheduleId,
        [FromQuery] byte diaSemana,
        [FromQuery] byte bloqueHorarioId,
        CancellationToken cancellationToken)
    {
        if (!TryGetActor(out var actor))
        {
            return User.HasClaim("amr", "mfa")
                ? Unauthorized()
                : Forbid();
        }

        var result = await _service.ChangeAsync(
            scheduleId,
            diaSemana,
            bloqueHorarioId,
            null,
            actor,
            cancellationToken);

        return Respond(result);
    }

    private bool TryGetActor(out Guid actor)
    {
        actor = Guid.Empty;

        if (!User.HasClaim("amr", "mfa"))
        {
            return false;
        }

        var text = User.FindFirstValue(ClaimTypes.NameIdentifier)
                   ?? User.FindFirstValue("sub");

        return Guid.TryParse(text, out actor);
    }

    private IActionResult Respond(
        AcademicScheduleSlotWriteResult result)
    {
        if (result.Succeeded)
        {
            return Ok(new
            {
                changed = result.Changed,
                horarioCursoId = result.HorarioCursoId
            });
        }

        var error = new
        {
            code = result.ErrorCode,
            message = result.ErrorMessage
        };

        return result.ErrorCode switch
        {
            "Draft.NotEditable" => Conflict(error),
            "Slot.SubgroupsNotSupported" => Conflict(error),
            "Slot.PeriodLimit" => Conflict(error),
            "Slot.Conflict" => Conflict(error),
            "Slot.OfferInvalid" => NotFound(error),
            _ => BadRequest(error)
        };
    }
}