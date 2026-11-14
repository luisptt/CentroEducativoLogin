using System.Data;
using System.Security.Claims;
using CentroEducativo.Identity.Api.Domain.Constants;
using CentroEducativo.Identity.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace CentroEducativo.Identity.Api.Controllers;

[ApiController]
[Route("api/attendance")]
[Authorize(Roles = ApplicationRoles.Teacher)]
public sealed class TeacherAttendanceReadController
    : ControllerBase
{
    private readonly ApplicationDbContext _db;

    public TeacherAttendanceReadController(
        ApplicationDbContext db)
    {
        _db = db;
    }

    [HttpGet("my-groups")]
    public async Task<IActionResult> GetMyGroups(
        [FromQuery] DateOnly? fecha,
        CancellationToken cancellationToken)
    {
        // La consulta requiere MFA completado.
        if (!User.HasClaim("amr", "mfa"))
        {
            return Forbid();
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

        if (fecha is null)
        {
            return BadRequest(
                new
                {
                    code = "Attendance.DateRequired",
                    message = "La fecha es obligatoria."
                });
        }

        // Guatemala utiliza UTC-06:00 todo el año.
        DateOnly hoyGuatemala =
            DateOnly.FromDateTime(
                DateTime.UtcNow.AddHours(-6));

        if (fecha.Value > hoyGuatemala)
        {
            return BadRequest(
                new
                {
                    code = "Attendance.FutureDateForbidden",
                    message =
                        "No se permiten fechas futuras."
                });
        }

        const string sql = """
            SELECT DISTINCT
                gsc.GradoSeccionCicloId,
                gsc.CicloEscolarId,
                g.Nombre AS Grado,
                s.Nombre AS Seccion
            FROM dbo.Usuarios AS u
            INNER JOIN dbo.PersonalInstitucional AS pi
                ON pi.UsuarioId = u.Id
            INNER JOIN dbo.Docente AS d
                ON d.PersonalId = pi.PersonalId
            INNER JOIN dbo.AsignacionDocenteCurso AS adc
                ON adc.DocenteId = d.PersonalId
            INNER JOIN dbo.OfertaCurso AS oc
                ON oc.OfertaCursoId = adc.OfertaCursoId
            INNER JOIN dbo.GradoSeccionCiclo AS gsc
                ON gsc.GradoSeccionCicloId =
                   oc.GradoSeccionCicloId
            INNER JOIN dbo.CicloEscolar AS ce
                ON ce.CicloEscolarId = gsc.CicloEscolarId
            INNER JOIN dbo.Grado AS g
                ON g.GradoId = gsc.GradoId
            INNER JOIN dbo.Seccion AS s
                ON s.SeccionId = gsc.SeccionId
            INNER JOIN dbo.HorarioCurso AS hc
                ON hc.OfertaCursoId = oc.OfertaCursoId
            INNER JOIN dbo.HorarioAcademico AS ha
                ON ha.HorarioAcademicoId =
                   hc.HorarioAcademicoId
            WHERE u.Id = @ActorUserId
              AND u.Activo = 1
              AND pi.Activo = 1
              AND oc.Activo = 1
              AND gsc.Activo = 1
              AND @Fecha BETWEEN ce.FechaInicio
                             AND ce.FechaFin
              AND @Fecha <= CONVERT(
                  date,
                  DATEADD(HOUR, -6, SYSUTCDATETIME())
              )
              AND adc.VigenteDesde <= @Fecha
              AND (
                  adc.VigenteHasta IS NULL
                  OR adc.VigenteHasta >= @Fecha
              )
              AND ha.GradoSeccionCicloId =
                  gsc.GradoSeccionCicloId
              AND ha.Estado = 'PUBLICADO'
              AND ha.VigenteDesde <= @Fecha
              AND (
                  ha.VigenteHasta IS NULL
                  OR ha.VigenteHasta >= @Fecha
              )
              AND hc.DiaSemana = @DiaSemana
            ORDER BY g.Nombre, s.Nombre;
            """;

        string connectionString =
            _db.Database.GetConnectionString()
            ?? throw new InvalidOperationException(
                "No existe la conexión SQL Server.");

        var grupos =
            new List<AttendanceAssignedGroupReadModel>();

        await using var connection =
            new SqlConnection(connectionString);

        await connection.OpenAsync(cancellationToken);

        await using var command =
            new SqlCommand(sql, connection);

        command.Parameters.Add(
            new SqlParameter(
                "@ActorUserId",
                SqlDbType.UniqueIdentifier)
            {
                Value = actorUserId
            });

        command.Parameters.Add(
            new SqlParameter(
                "@Fecha",
                SqlDbType.Date)
            {
                Value = fecha.Value.ToDateTime(
                    TimeOnly.MinValue)
            });

        // Lunes = 1; domingo = 7.
        byte diaSemana = (byte)(
            ((int)fecha.Value.DayOfWeek + 6) % 7 + 1
        );

        command.Parameters.Add(
            new SqlParameter(
                "@DiaSemana",
                SqlDbType.TinyInt)
            {
                Value = diaSemana
            });

        await using var reader =
            await command.ExecuteReaderAsync(
                cancellationToken);

        while (
            await reader.ReadAsync(cancellationToken)
        )
        {
            grupos.Add(
                new AttendanceAssignedGroupReadModel(
                    reader.GetInt64(0),
                    reader.GetInt16(1),
                    reader.GetString(2),
                    reader.GetString(3)
                )
            );
        }

        return Ok(grupos);
    }
}

public sealed record AttendanceAssignedGroupReadModel(
    long GradoSeccionCicloId,
    short CicloEscolarId,
    string Grado,
    string Seccion
);