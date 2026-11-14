using System.Security.Claims;
using CentroEducativo.Identity.Api.Application.Abstractions.Academic;
using CentroEducativo.Identity.Api.Application.Academic;
using CentroEducativo.Identity.Api.Contracts.Academic;
using CentroEducativo.Identity.Api.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CentroEducativo.Identity.Api.Controllers;

[ApiController]
[Authorize(Roles = ApplicationRoles.Administrator + "," + ApplicationRoles.Director)]
[Route("api/academic")]
public sealed class AcademicController
    : ControllerBase
{
    private readonly IAcademicReadService
        _academicReadService;

    private readonly IAcademicWriteService
        _academicWriteService;
    
    private readonly IAcademicScheduleReadService
    _academicScheduleReadService;

    public AcademicController(
        IAcademicReadService academicReadService,
        IAcademicWriteService academicWriteService,
        IAcademicScheduleReadService
            academicScheduleReadService)
    {
        _academicReadService =
            academicReadService;

        _academicWriteService =
            academicWriteService;

        _academicScheduleReadService =
            academicScheduleReadService;
    }

        [HttpGet("capabilities")]
    public IActionResult GetCapabilities()
    {
        return Ok(new
        {
            canCreateCycles =
                User.IsInRole(ApplicationRoles.Director),
            canPublishSchedules = User.IsInRole(ApplicationRoles.Administrator)
        });
    }
    [HttpGet("cycles")]
    public async Task<IActionResult>
        GetCycles(
            CancellationToken cancellationToken)
    {
        var cycles =
            await _academicReadService
                .GetCyclesAsync(
                    cancellationToken);

        return Ok(cycles);
    }

    [HttpGet(
        "cycles/{cicloEscolarId:int}/groups")]
    public async Task<IActionResult>
        GetGroups(
            short cicloEscolarId,
            CancellationToken cancellationToken)
    {
        var groups =
            await _academicReadService
                .GetGroupsAsync(
                    cicloEscolarId,
                    cancellationToken);

        return Ok(groups);
    }

    [HttpGet(
        "groups/{gradoSeccionCicloId:long}/courses")]
    public async Task<IActionResult>
        GetCourses(
            long gradoSeccionCicloId,
            CancellationToken cancellationToken)
    {
        var courses =
            await _academicReadService
                .GetCoursesAsync(
                    gradoSeccionCicloId,
                    cancellationToken);

        return Ok(courses);
    }

    [HttpGet("teachers")]
    public async Task<IActionResult>
        GetTeachers(
            CancellationToken cancellationToken)
    {
        var teachers =
            await _academicReadService
                .GetTeachersAsync(
                    cancellationToken);

        return Ok(teachers);
    }

    [HttpGet(
        "groups/{gradoSeccionCicloId:long}/schedule")]
    [ProducesResponseType(
        StatusCodes.Status200OK)]
    [ProducesResponseType(
        StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(
        StatusCodes.Status403Forbidden)]
    [ProducesResponseType(
        StatusCodes.Status404NotFound)]
    public async Task<IActionResult>
        GetSchedule(
            long gradoSeccionCicloId,
            CancellationToken cancellationToken)
    {
        if (gradoSeccionCicloId <= 0)
        {
            return BadRequest(
                new
                {
                    code = "AcademicGroup.Invalid",
                    message =
                        "El grupo académico no es válido."
                });
        }

        var schedule =
            await _academicScheduleReadService
                .GetScheduleAsync(
                    gradoSeccionCicloId,
                    cancellationToken);

        if (schedule is null)
        {
            return NotFound(
                new
                {
                    code = "Schedule.NotFound",
                    message =
                        "No existe un horario académico "
                        + "para el grupo seleccionado."
                });
        }

        return Ok(schedule);
    }

    [Authorize(Roles = ApplicationRoles.Administrator + "," + ApplicationRoles.Director)]
    [HttpPut(
        "course-offers/{ofertaCursoId:long}/teacher-assignment")]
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
    public async Task<IActionResult>
        AssignTeacher(
            long ofertaCursoId,
            [FromBody]
            AssignTeacherRequest request,
            CancellationToken cancellationToken)
    {
        string? userIdText =
            User.FindFirstValue(
                ClaimTypes.NameIdentifier)
            ?? User.FindFirstValue("sub");

        if (!Guid.TryParse(
                userIdText,
                out Guid actorUserId))
        {
            return Unauthorized();
        }

        var result =
            await _academicWriteService
                .AssignTeacherAsync(
                    new AssignTeacherCommand(
                        ofertaCursoId,
                        request.DocenteId,
                        request.VigenteDesde,
                        actorUserId),
                    cancellationToken);

        if (result.Succeeded)
        {
            return Ok(new
            {
                changed = result.Changed,
                assignment =
                    result.Assignment
            });
        }

        var error =
            result.Errors.First();

        return error.Code switch
        {
            "Offer.NotFound" =>
                NotFound(error),

            "Assignment.InvalidStartDate" =>
                Conflict(error),

            "Offer.Invalid"
                or "Offer.Inactive"
                or "Teacher.Invalid"
                or "Teacher.NotFound"
                or "Assignment.DateOutsideCycle"
                    => BadRequest(error),

            _ => BadRequest(error)
        };
    }
    [Authorize(Roles = ApplicationRoles.Administrator)]
    [HttpPut(
        "schedules/{horarioAcademicoId:long}/publish")]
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
    public async Task<IActionResult>
        PublishSchedule(
            long horarioAcademicoId,
            [FromBody]
            PublishScheduleRequest request,
            CancellationToken cancellationToken)
    {
        string? userIdText =
            User.FindFirstValue(
                ClaimTypes.NameIdentifier)
            ?? User.FindFirstValue("sub");

        if (!Guid.TryParse(
                userIdText,
                out Guid actorUserId))
        {
            return Unauthorized();
        }

        string? actorRole =
            User.FindFirstValue("role")
            ?? User.FindFirstValue(
                ClaimTypes.Role);

        if (string.IsNullOrWhiteSpace(
                actorRole))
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
            await _academicWriteService
                .PublishScheduleAsync(
                    new PublishScheduleCommand(
                        horarioAcademicoId,
                        request.VigenteDesde,
                        actorUserId,
                        actorUserName,
                        actorRole,
                        correlationId),
                    cancellationToken);

        if (result.Succeeded)
        {
            return Ok(new
            {
                changed = result.Changed,
                schedule = result.Schedule
            });
        }

        var error =
            result.Errors.First();

        return error.Code switch
        {
            "Schedule.NotFound" =>
                NotFound(error),

            "Schedule.InvalidState"
                or "Schedule.ActivePublishedExists"
                    => Conflict(error),

            "Schedule.Invalid"
                or "Schedule.InvalidStartDate"
                or "Schedule.DateOutsideCycle"
                or "Schedule.InvalidLogicalBlocks"
                or "Schedule.InvalidGroupCoverage"
                or "Schedule.InvalidGroupPeriods"
                or "Schedule.InvalidCourseFrequency"
                    => BadRequest(error),

            _ => BadRequest(error)
        };
    }
}