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
public sealed class TeacherAttendanceStudentsController
    : ControllerBase
{
    private readonly ApplicationDbContext _db;

    public TeacherAttendanceStudentsController(
        ApplicationDbContext db)
    {
        _db = db;
    }

    [HttpGet("{gradoSeccionCicloId:long}/students")]
    public async Task<IActionResult> GetStudents(
        long gradoSeccionCicloId,
        [FromQuery] DateOnly? fecha,
        CancellationToken cancellationToken)
    {
        // 1. MFA obligatorio.
        if (!User.HasClaim("amr", "mfa"))
        {
            return Forbid();
        }

        // 2. Identificar al usuario del JWT.
        string? userIdText =
            User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? User.FindFirstValue("sub");

        if (!Guid.TryParse(
                userIdText,
                out Guid actorUserId))
        {
            return Unauthorized();
        }

        // 3. Validar el grupo.
        if (gradoSeccionCicloId <= 0)
        {
            return BadRequest(
                new
                {
                    code = "Attendance.GroupInvalid",
                    message = "El grupo no es válido."
                });
        }

        // 4. Fecha obligatoria.
        if (fecha is null)
        {
            return BadRequest(
                new
                {
                    code = "Attendance.DateRequired",
                    message = "La fecha es obligatoria."
                });
        }

        // 5. No se permiten fechas futuras.
        DateOnly hoyGuatemala =
            DateOnly.FromDateTime(
                DateTime.UtcNow.AddHours(-6));

        if (fecha.Value > hoyGuatemala)
        {
            return BadRequest(
                new
                {
                    code = "Attendance.FutureDateForbidden",
                    message = "No se permiten fechas futuras."
                });
        }

        // 6. Autorización real de grupo y horario.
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
                        ON ce.CicloEscolarId =
                           gsc.CicloEscolarId
                    INNER JOIN dbo.HorarioCurso AS hc
                        ON hc.OfertaCursoId =
                           oc.OfertaCursoId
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
                      AND @Fecha <= CONVERT(
                          date,
                          DATEADD(HOUR, -6, SYSUTCDATETIME())
                      )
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

        // 7. Consultar únicamente inscripciones del grupo.
        const string studentsSql = """
            SELECT
                ie.InscripcionEstudianteId,
                p.Nombres,
                p.Apellidos,
                e.CodigoMineduc
            FROM dbo.GradoSeccionCiclo AS gsc
            INNER JOIN dbo.InscripcionEstudiante AS ie
                ON ie.CicloEscolarId = gsc.CicloEscolarId
               AND ie.GradoId = gsc.GradoId
               AND ie.SeccionId = gsc.SeccionId
            INNER JOIN dbo.Estudiante AS e
                ON e.EstudianteId = ie.EstudianteId
            INNER JOIN dbo.Persona AS p
                ON p.PersonaId = e.PersonaId
            WHERE gsc.GradoSeccionCicloId = @GrupoId
              AND ie.Estado = 'ACTIVA'
              AND ie.FechaInscripcion <= @Fecha
            ORDER BY
                p.Apellidos,
                p.Nombres,
                ie.InscripcionEstudianteId;
            """;

        string connectionString =
            _db.Database.GetConnectionString()
            ?? throw new InvalidOperationException(
                "No existe la conexión SQL Server.");

        DateTime fechaSql =
            fecha.Value.ToDateTime(TimeOnly.MinValue);

        // SQL Server usa lunes=1, domingo=7.
        byte diaSemana = (byte)(
            ((int)fecha.Value.DayOfWeek + 6) % 7 + 1
        );

        await using var connection =
            new SqlConnection(connectionString);

        await connection.OpenAsync(cancellationToken);

        // 8. Comprobar permiso antes de leer estudiantes.
        await using (var authorizationCommand =
            new SqlCommand(
                authorizationSql,
                connection))
        {
            AddParameters(
                authorizationCommand,
                actorUserId,
                gradoSeccionCicloId,
                fechaSql,
                diaSemana);

            object? permissionResult =
                await authorizationCommand.ExecuteScalarAsync(
                    cancellationToken);

            bool autorizado =
                permissionResult is bool permitido &&
                permitido;

            if (!autorizado)
            {
                return Forbid();
            }
        }

        // 9. Obtener estudiantes del grupo autorizado.
        var estudiantes =
            new List<AttendanceStudentReadModel>();

        await using (var studentsCommand =
            new SqlCommand(
                studentsSql,
                connection))
        {
            AddParameters(
                studentsCommand,
                actorUserId,
                gradoSeccionCicloId,
                fechaSql,
                diaSemana);

            await using var reader =
                await studentsCommand.ExecuteReaderAsync(
                    cancellationToken);

            while (
                await reader.ReadAsync(cancellationToken)
            )
            {
                string nombres = reader.GetString(1);
                string apellidos = reader.GetString(2);

                string nombreCompleto =
                    $"{nombres} {apellidos}".Trim();

                estudiantes.Add(
                    new AttendanceStudentReadModel(
                        reader.GetInt64(0),
                        nombreCompleto,
                        reader.IsDBNull(3)
                            ? null
                            : reader.GetString(3)
                    )
                );
            }
        }

        // No almacenar en caché información académica.
        Response.Headers.CacheControl = "no-store";

        return Ok(estudiantes);
    }

    private static void AddParameters(
        SqlCommand command,
        Guid actorUserId,
        long grupoId,
        DateTime fecha,
        byte diaSemana)
    {
        command.Parameters.Add(
            new SqlParameter(
                "@ActorUserId",
                SqlDbType.UniqueIdentifier)
            {
                Value = actorUserId
            });

        command.Parameters.Add(
            new SqlParameter(
                "@GrupoId",
                SqlDbType.BigInt)
            {
                Value = grupoId
            });

        command.Parameters.Add(
            new SqlParameter(
                "@Fecha",
                SqlDbType.Date)
            {
                Value = fecha
            });

        command.Parameters.Add(
            new SqlParameter(
                "@DiaSemana",
                SqlDbType.TinyInt)
            {
                Value = diaSemana
            });
    }
}

public sealed record AttendanceStudentReadModel(
    long InscripcionEstudianteId,
    string NombreCompleto,
    string? CodigoMineduc
);