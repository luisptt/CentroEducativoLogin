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
     * F.4
     * APROBACIÓN DE CORRECCIÓN POR SECRETARÍA
     * =====================================================
     */

    [HttpPut(
        "correction-requests/{solicitudId:long}/approve")]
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
        StatusCodes.Status409Conflict)]
    public async Task<IActionResult>
        ApproveCorrectionRequest(
            long solicitudId,
            [FromBody]
            ApproveAttendanceCorrectionRequest request,
            CancellationToken cancellationToken)
    {
        if (!User.HasClaim("amr", "mfa"))
        {
            return Forbid();
        }

        if (solicitudId <= 0)
        {
            return BadRequest(
                new AttendanceWriteError(
                    "Attendance.CorrectionRequestInvalid",
                    "La solicitud de corrección indicada "
                    + "no es válida."));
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
                .ApproveCorrectionRequestAsync(
                    new ApproveAttendanceCorrectionCommand(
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

        /*
         * Los errores 516xx representan rechazo de
         * reglas transaccionales del motor SQL.
         */
        if (error.Code.StartsWith(
                "Attendance.SqlRule.",
                StringComparison.Ordinal))
        {
            return Conflict(error);
        }

        return BadRequest(error);
    }
}

