using System.Security.Claims;
using CentroEducativo.Identity.Api.Application.Attendance;
using CentroEducativo.Identity.Api.Contracts.Attendance;
using CentroEducativo.Identity.Api.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CentroEducativo.Identity.Api.Controllers;

public sealed partial class AttendanceController
{
    /*
     * =====================================================
     * F.3
     * SOLICITUD DE CORRECCIÓN POR MAESTRO
     * =====================================================
     */

    [HttpPost("correction-requests")]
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
        CreateCorrectionRequest(
            [FromBody]
            CreateAttendanceCorrectionRequest request,
            CancellationToken cancellationToken)
    {
        if (!User.HasClaim("amr", "mfa"))
        {
            return Forbid();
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
                .CreateCorrectionRequestAsync(
                    new CreateAttendanceCorrectionCommand(
                        request.Fecha,
                        request.AsistenciaEstudianteId,
                        request.EstadoSolicitado,
                        request.ObservacionSolicitada,
                        request.Motivo,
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

            "Attendance.NotFound" =>
                NotFound(error),

            "Attendance.PendingCorrectionExists" =>
                Conflict(error),

            _ =>
                BadRequest(error)
        };
    }
}

