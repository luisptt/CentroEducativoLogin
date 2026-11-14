using System.Security.Claims;
using CentroEducativo.Identity.Api.Application.Attendance;
using CentroEducativo.Identity.Api.Contracts.Attendance;
using CentroEducativo.Identity.Api.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CentroEducativo.Identity.Api.Controllers;

public sealed partial class AttendanceController
{
    [HttpPut("correction-requests/{solicitudId:long}/reject")]
    [Authorize(Roles = ApplicationRoles.Secretary)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> RejectCorrectionRequest(
        long solicitudId,
        [FromBody] RejectAttendanceCorrectionRequest request,
        CancellationToken cancellationToken)
    {
        // MFA obligatorio, comprobado expresamente.
        if (!User.HasClaim("amr", "mfa"))
        {
            return Forbid();
        }

        if (solicitudId <= 0)
        {
            return BadRequest(new AttendanceWriteError(
                "Attendance.CorrectionRequestInvalid",
                "La solicitud indicada no es valida."));
        }

        string comentario = request.ComentarioResolucion?.Trim()
            ?? string.Empty;

        if (comentario.Length < 10 || comentario.Length > 500)
        {
            return BadRequest(new AttendanceWriteError(
                "Attendance.RejectionReasonInvalid",
                "El motivo debe contener entre 10 y 500 caracteres."));
        }

        string? userIdText =
            User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? User.FindFirstValue("sub");

        if (!Guid.TryParse(userIdText, out Guid actorUserId))
        {
            return Unauthorized();
        }

        string? actorRole =
            User.FindFirstValue("role")
            ?? User.FindFirstValue(ClaimTypes.Role);

        if (string.IsNullOrWhiteSpace(actorRole))
        {
            return Unauthorized();
        }

        string actorUserName =
            User.Identity?.Name
            ?? User.FindFirstValue("name")
            ?? User.FindFirstValue(ClaimTypes.Name)
            ?? actorUserId.ToString();

        string correlationId = HttpContext.TraceIdentifier;

        var result =
            await _attendanceWriteService.RejectCorrectionRequestAsync(
                new RejectAttendanceCorrectionCommand(
                    solicitudId,
                    comentario,
                    actorUserId,
                    actorUserName,
                    actorRole,
                    correlationId),
                cancellationToken);

        if (result.Succeeded)
        {
            return Ok(new { request = result.Request });
        }

        var error = result.Errors.First();

        return error.Code switch
        {
            "Attendance.SqlRule.51706" => NotFound(error),

            "Attendance.SqlRule.51707"
                or "Attendance.SqlRule.51708" => Conflict(error),

            "Attendance.SqlRule.51702"
                or "Attendance.SqlRule.51703"
                or "Actor.RoleForbidden" => Forbid(),

            _ => BadRequest(error)
        };
    }
}
