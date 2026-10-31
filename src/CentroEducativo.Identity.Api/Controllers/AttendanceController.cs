using System.Security.Claims;
using CentroEducativo.Identity.Api.Application.Abstractions.Attendance;
using CentroEducativo.Identity.Api.Application.Attendance;
using CentroEducativo.Identity.Api.Contracts.Attendance;
using CentroEducativo.Identity.Api.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CentroEducativo.Identity.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/attendance")]
public sealed partial class AttendanceController
    : ControllerBase
{
    private readonly IAttendanceWriteService
        _attendanceWriteService;

    public AttendanceController(
        IAttendanceWriteService attendanceWriteService)
    {
        _attendanceWriteService =
            attendanceWriteService;
    }


    /* =====================================================
       F.1 - SOLICITUD RETROACTIVA POR MAESTRO
       ===================================================== */

    [HttpPost("retroactive-requests")]
    [Authorize(
        Roles = ApplicationRoles.Teacher)]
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
        CreateRetroactiveRequest(
            [FromBody]
            CreateRetroactiveAttendanceRequest request,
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

        var detail =
            request.Detalle
                .Select(
                    item =>
                        new RetroactiveAttendanceDetailCommand(
                            item.InscripcionEstudianteId,
                            item.Estado,
                            item.Observacion))
                .ToArray();

        var result =
            await _attendanceWriteService
                .CreateRetroactiveRequestAsync(
                    new CreateRetroactiveAttendanceCommand(
                        request.GradoSeccionCicloId,
                        request.FechaAsistencia,
                        request.Motivo,
                        detail,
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
                    request =
                        result.Request
                });
        }

        var error =
            result.Errors.First();

        return error.Code switch
        {
            "Actor.Invalid" =>
                Unauthorized(error),

            "Actor.RoleForbidden"
                or
            "Attendance.TeacherNotAuthorized" =>
                StatusCode(
                    StatusCodes.Status403Forbidden,
                    error),

            "Attendance.GroupNotFound" =>
                NotFound(error),

            "Attendance.OfficialExists"
                or
            "Attendance.PendingRequestExists" =>
                Conflict(error),

            _ =>
                BadRequest(error)
        };
    }


    /* =====================================================
       F.2 - APROBACIÓN RETROACTIVA POR SECRETARÍA
       ===================================================== */

    [HttpPut(
        "retroactive-requests/{solicitudId:long}/approve")]
    [Authorize(
        Roles = ApplicationRoles.Secretary)]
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
        ApproveRetroactiveRequest(
            long solicitudId,
            [FromBody]
            ApproveRetroactiveAttendanceRequest request,
            CancellationToken cancellationToken)
    {
        if (solicitudId <= 0)
        {
            return BadRequest(
                new AttendanceWriteError(
                    "Attendance.RequestInvalid",
                    "La solicitud indicada no es válida."));
        }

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
            await _attendanceWriteService
                .ApproveRetroactiveRequestAsync(
                    new ApproveRetroactiveAttendanceCommand(
                        solicitudId,
                        request.ComentarioResolucion,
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
                    request =
                        result.Request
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

            "Attendance.RequestNotFound" =>
                NotFound(error),

            "Attendance.RequestNotPending" =>
                Conflict(error),

            _ =>
                BadRequest(error)
        };
    }
}
