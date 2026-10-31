using CentroEducativo.Identity.Api.Application.Abstractions.Reports;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;

namespace CentroEducativo.Identity.Api.Controllers;

[ApiController]
[Route("api/reports/attendance")]
[Authorize(Policy = "AttendanceReportReaders")]
public sealed class AttendanceReportsController
    : ControllerBase
{
    private readonly IAttendanceReportReadService _reports;

    public AttendanceReportsController(
        IAttendanceReportReadService reports
    )
    {
        _reports = reports;
    }

    [HttpGet("cycles")]
    public async Task<IActionResult> GetCycles(
        CancellationToken cancellationToken
    )
    {
        var ciclos =
            await _reports.GetCyclesAsync(
                cancellationToken
            );

        return Ok(ciclos);
    }

    [HttpGet("daily-ranking")]
    public async Task<IActionResult> GetDailyRanking(
        [FromQuery] short? cicloEscolarId,
        [FromQuery] DateOnly? fecha,
        CancellationToken cancellationToken
    )
    {
        var error = await CheckFiltersAsync(
            cicloEscolarId,
            fecha,
            cancellationToken
        );

        if (error is not null)
        {
            return BadRequest(
                new { message = error }
            );
        }

        try
        {
            var ranking =
                await _reports.GetDailyRankingAsync(
                    cicloEscolarId!.Value,
                    fecha!.Value,
                    cancellationToken
                );

            return Ok(ranking);
        }
        catch (SqlException ex)
            when (ex.Number is 55001 or 55002)
        {
            return BadRequest(
                new
                {
                    message =
                        "Los filtros no son válidos " +
                        "para el ciclo seleccionado."
                }
            );
        }
    }

    [HttpGet("daily-absences")]
    public async Task<IActionResult> GetDailyAbsences(
        [FromQuery] short? cicloEscolarId,
        [FromQuery] DateOnly? fecha,
        [FromQuery] long? gradoSeccionCicloId,
        CancellationToken cancellationToken
    )
    {
        var error = await CheckFiltersAsync(
            cicloEscolarId,
            fecha,
            cancellationToken
        );

        if (error is not null)
        {
            return BadRequest(
                new { message = error }
            );
        }

        if (
            gradoSeccionCicloId is null or <= 0
        )
        {
            return BadRequest(
                new
                {
                    message =
                        "El grupo académico es obligatorio."
                }
            );
        }

        try
        {
            var ausentes =
                await _reports.GetDailyAbsencesAsync(
                    cicloEscolarId!.Value,
                    fecha!.Value,
                    gradoSeccionCicloId.Value,
                    cancellationToken
                );

            return Ok(ausentes);
        }
        catch (SqlException ex)
            when (ex.Number is 55003 or 55004)
        {
            return BadRequest(
                new
                {
                    message =
                        "El grupo no corresponde al ciclo " +
                        "y fecha seleccionados."
                }
            );
        }
    }

    private async Task<string?> CheckFiltersAsync(
        short? cicloEscolarId,
        DateOnly? fecha,
        CancellationToken cancellationToken
    )
    {
        if (
            cicloEscolarId is null or <= 0
            || fecha is null
        )
        {
            return
                "El ciclo escolar y la fecha son obligatorios.";
        }

        var ciclos =
            await _reports.GetCyclesAsync(
                cancellationToken
            );

        var ciclo = ciclos.FirstOrDefault(
            x =>
                x.CicloEscolarId ==
                cicloEscolarId.Value
        );

        if (ciclo is null)
        {
            return
                "No existe el ciclo escolar solicitado.";
        }

        if (
            fecha.Value < ciclo.FechaInicio
            || fecha.Value > ciclo.FechaFin
        )
        {
            return
                "La fecha está fuera del ciclo escolar solicitado.";
        }

        return null;
    }
}