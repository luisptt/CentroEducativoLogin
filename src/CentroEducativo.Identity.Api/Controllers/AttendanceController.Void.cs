using System.Security.Claims;
using CentroEducativo.Identity.Api.Application.Attendance;
using CentroEducativo.Identity.Api.Contracts.Attendance;
using CentroEducativo.Identity.Api.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CentroEducativo.Identity.Api.Controllers;

public sealed partial class AttendanceController
{
    [HttpPut(
        "retroactive-requests/{solicitudId:long}/void")]
    [Authorize(Roles = ApplicationRoles.Administrator)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> VoidRetroactiveRequest(
        long solicitudId,
        [FromBody] VoidRetroactiveAttendanceRequest request,
        CancellationToken cancellationToken)
    {
        // MFA obligatorio para la operacion administrativa.
        if (!User.HasClaim("amr", "mfa"))
        {
            return Forbid();
        }

        if (solicitudId <= 0)
        {
            return BadRequest(
                new AttendanceWriteError(
                    "Attendance.VoidRequestInvalid",
                    "La solicitud indicada no es valida."));
        }

        if (request is null ||
            string.IsNullOrWhiteSpace(request.MotivoAnulacion))
        {
            return BadRequest(
                new AttendanceWriteError(
                    "Attendance.VoidReasonRequired",
                    "Debe indicar el motivo de anulacion."));
        }

        if (request.MotivoAnulacion.Trim().Length > 500)
        {
            return BadRequest(
                new AttendanceWriteError(
                    "Attendance.VoidReasonInvalid",
                    "El motivo no puede superar 500 caracteres."));
        }

        string? userIdText =
            User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? User.FindFirstValue("sub");

        if (!Guid.TryParse(
            userIdText,
            out Guid actorUserId))
        {
            return Unauthorized();
        }

        string actorUserName =
            User.Identity?.Name
            ?? User.FindFirstValue("name")
            ?? User.FindFirstValue(ClaimTypes.Name)
            ?? actorUserId.ToString();

        // El rol ya fue comprobado por [Authorize].
        const string actorRole =
            ApplicationRoles.Administrator;

        var command =
            new VoidRetroactiveAttendanceCommand(
                solicitudId,
                request.MotivoAnulacion.Trim(),
                actorUserId,
                actorUserName,
                actorRole,
                HttpContext.TraceIdentifier);

        var result =
            await _attendanceWriteService
                .VoidRetroactiveRequestAsync(
                    command,
                    cancellationToken);

        if (result.Succeeded)
        {
            return Ok(new
            {
                request = result.Request
            });
        }

        var error = result.Errors.First();

        return error.Code switch
        {
            "Actor.Invalid" => Unauthorized(error),

            "Actor.RoleForbidden" => Forbid(),

            "Attendance.VoidRequestNotFound" =>
                NotFound(error),

            "Attendance.VoidRequestNotPending"
                or "Attendance.VoidOfficialExists"
                or "Attendance.VoidConflict" =>
                Conflict(error),

            _ => BadRequest(error)
        };
    }
}