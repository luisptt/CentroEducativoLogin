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
[Route("api/attendance/my-groups")]
[Authorize(Roles = ApplicationRoles.Teacher)]
public sealed class TeacherAttendanceCorrectionReadController
    : ControllerBase
{
    private readonly ApplicationDbContext _db;

    public TeacherAttendanceCorrectionReadController(
        ApplicationDbContext db)
    {
        _db = db;
    }

    [HttpGet("{gradoSeccionCicloId:long}/official-attendance")]
    public async Task<IActionResult> GetOfficialAttendance(
        long gradoSeccionCicloId,
        [FromQuery] DateOnly? fecha,
        CancellationToken cancellationToken)
    {
        // 1. MFA obligatorio.
        if (!User.HasClaim("amr", "mfa"))
        {
            return Forbid();
        }

        // 2. Identificar al Maestro autenticado.
        string? userIdText =
            User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? User.FindFirstValue("sub");

        if (!Guid.TryParse(userIdText, out Guid actorUserId))
        {
            return Unauthorized();
        }

        // 3. Validar grupo y fecha.
        if (gradoSeccionCicloId <= 0)
        {
            return BadRequest(new
            {
                code = "Attendance.GroupInvalid",
                message = "El grupo no es valido."
            });
        }

        if (fecha is null)
        {
            return BadRequest(new
            {
                code = "Attendance.DateRequired",
                message = "Debe indicar una fecha."
            });
        }

        DateOnly hoyGuatemala = DateOnly.FromDateTime(
            DateTime.UtcNow.AddHours(-6));

        if (fecha.Value > hoyGuatemala)
        {
            return BadRequest(new
            {
                code = "Attendance.FutureDateForbidden",
                message = "No se permiten fechas futuras."
            });
        }

        // 4. Autorizacion del Maestro para grupo y fecha.
        const string authorizationSql = """
            SELECT CAST(
                CASE WHEN EXISTS
                (
                    SELECT 1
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
                      AND gsc.GradoSeccionCicloId = @GrupoId

                      AND @Fecha BETWEEN ce.FechaInicio
                                     AND ce.FechaFin

                      AND adc.VigenteDesde <= @Fecha

                      AND (
                          adc.VigenteHasta IS NULL
                          OR adc.VigenteHasta >= @Fecha
                      )

                      AND ha.GradoSeccionCicloId = @GrupoId
                      AND ha.Estado = 'PUBLICADO'
                      AND ha.VigenteDesde <= @Fecha

                      AND (
                          ha.VigenteHasta IS NULL
                          OR ha.VigenteHasta >= @Fecha
                      )

                      AND hc.DiaSemana = @DiaSemana
                )
                THEN 1 ELSE 0 END
                AS bit
            );
            """;

        // 5. Consultar exclusivamente registros oficiales.
        const string attendanceSql = """
            SELECT
                a.AsistenciaEstudianteId,
                a.InscripcionEstudianteId,
                CONCAT(
                    p.Nombres,
                    N' ',
                    p.Apellidos
                ) AS NombreCompleto,
                e.CodigoMineduc,
                a.Estado,
                a.Observacion

            FROM dbo.AsistenciaEstudiante AS a

            INNER JOIN dbo.InscripcionEstudiante AS ie
                ON ie.InscripcionEstudianteId =
                   a.InscripcionEstudianteId

            INNER JOIN dbo.GradoSeccionCiclo AS gsc
                ON gsc.CicloEscolarId = ie.CicloEscolarId
               AND gsc.GradoId = ie.GradoId
               AND gsc.SeccionId = ie.SeccionId

            INNER JOIN dbo.Estudiante AS e
                ON e.EstudianteId = ie.EstudianteId

            INNER JOIN dbo.Persona AS p
                ON p.PersonaId = e.PersonaId

            WHERE gsc.GradoSeccionCicloId = @GrupoId
              AND a.Fecha = @Fecha

            ORDER BY
                p.Apellidos,
                p.Nombres,
                a.AsistenciaEstudianteId;
            """;

        string connectionString =
            _db.Database.GetConnectionString()
            ?? throw new InvalidOperationException(
                "No existe la conexion SQL Server.");

        DateTime fechaSql =
            fecha.Value.ToDateTime(TimeOnly.MinValue);

        byte diaSemana = (byte)(
            ((int)fecha.Value.DayOfWeek + 6) % 7 + 1
        );

        await using var connection =
            new SqlConnection(connectionString);

        await connection.OpenAsync(cancellationToken);

        // 6. Comprobar autorizacion antes de consultar.
        await using (var authorizationCommand =
            new SqlCommand(authorizationSql, connection))
        {
            AddParameters(
                authorizationCommand,
                gradoSeccionCicloId,
                fechaSql);

            authorizationCommand.Parameters.Add(
                new SqlParameter(
                    "@ActorUserId",
                    SqlDbType.UniqueIdentifier)
                {
                    Value = actorUserId
                });

            authorizationCommand.Parameters.Add(
                new SqlParameter(
                    "@DiaSemana",
                    SqlDbType.TinyInt)
                {
                    Value = diaSemana
                });

            object? result =
                await authorizationCommand.ExecuteScalarAsync(
                    cancellationToken);

            if (result is not bool autorizado || !autorizado)
            {
                return Forbid();
            }
        }

        // 7. Consultar las asistencias oficiales.
        var asistencias =
            new List<TeacherOfficialAttendanceReadModel>();

        await using (var command =
            new SqlCommand(attendanceSql, connection))
        {
            AddParameters(
                command,
                gradoSeccionCicloId,
                fechaSql);

            await using var reader =
                await command.ExecuteReaderAsync(
                    cancellationToken);

            while (await reader.ReadAsync(cancellationToken))
            {
                asistencias.Add(
                    new TeacherOfficialAttendanceReadModel(
                        reader.GetInt64(0),
                        reader.GetInt64(1),
                        reader.GetString(2),
                        reader.IsDBNull(3)
                            ? null
                            : reader.GetString(3),
                        reader.GetString(4),
                        reader.IsDBNull(5)
                            ? null
                            : reader.GetString(5)
                    ));
            }
        }

        return Ok(asistencias);
    }

    private static void AddParameters(
        SqlCommand command,
        long grupoId,
        DateTime fecha)
    {
        command.Parameters.Add(
            new SqlParameter("@GrupoId", SqlDbType.BigInt)
            {
                Value = grupoId
            });

        command.Parameters.Add(
            new SqlParameter("@Fecha", SqlDbType.Date)
            {
                Value = fecha
            });
    }
}

public sealed record TeacherOfficialAttendanceReadModel(
    long AsistenciaEstudianteId,
    long InscripcionEstudianteId,
    string NombreCompleto,
    string? CodigoMineduc,
    string Estado,
    string? Observacion
);