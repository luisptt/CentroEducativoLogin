using System.Data;
using CentroEducativo.Identity.Api.Domain.Constants;
using CentroEducativo.Identity.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace CentroEducativo.Identity.Api.Controllers;

[ApiController]
[Route("api/attendance/retroactive-requests")]
[Authorize(Roles = ApplicationRoles.Secretary)]
public sealed class SecretaryAttendanceRequestsController
    : ControllerBase
{
    private readonly ApplicationDbContext _db;

    public SecretaryAttendanceRequestsController(
        ApplicationDbContext db)
    {
        _db = db;
    }

    // =====================================================
    // F.3 - LISTAR SOLICITUDES PENDIENTES
    // =====================================================

    [HttpGet("pending")]
    public async Task<IActionResult> GetPending(
        CancellationToken cancellationToken)
    {
        if (!User.HasClaim("amr", "mfa"))
        {
            return Forbid();
        }

        const string sql = """
            SELECT TOP (100)
                sr.SolicitudRegistroAsistenciaRetroactivaId,
                sr.GradoSeccionCicloId,
                sr.FechaAsistencia,
                g.Nombre AS Grado,
                sec.Nombre AS Seccion,
                COALESCE(
                    NULLIF(u.UserName, N''),
                    N'Usuario no disponible'
                ) AS Maestro,
                sr.Motivo,
                sr.SolicitadoEnUtc,
                (
                    SELECT COUNT_BIG(*)
                    FROM dbo.DetalleSolicitudAsistenciaRetroactiva AS d
                    WHERE d.SolicitudRegistroAsistenciaRetroactivaId =
                          sr.SolicitudRegistroAsistenciaRetroactivaId
                ) AS TotalDetalles
            FROM dbo.SolicitudRegistroAsistenciaRetroactiva AS sr
            INNER JOIN dbo.GradoSeccionCiclo AS gsc
                ON gsc.GradoSeccionCicloId =
                   sr.GradoSeccionCicloId
            INNER JOIN dbo.Grado AS g
                ON g.GradoId = gsc.GradoId
            INNER JOIN dbo.Seccion AS sec
                ON sec.SeccionId = gsc.SeccionId
            LEFT JOIN dbo.Usuarios AS u
                ON u.Id = sr.SolicitadoPorUsuarioId
            WHERE sr.EstadoSolicitud = 'PENDIENTE'
            ORDER BY
                sr.SolicitadoEnUtc ASC,
                sr.SolicitudRegistroAsistenciaRetroactivaId ASC;
            """;

        var solicitudes =
            new List<SecretaryAttendanceRequestReadModel>();

        await using var connection =
            new SqlConnection(GetConnectionString());

        await connection.OpenAsync(cancellationToken);

        await using var command =
            new SqlCommand(sql, connection);

        await using var reader =
            await command.ExecuteReaderAsync(
                cancellationToken);

        while (await reader.ReadAsync(cancellationToken))
        {
            solicitudes.Add(ReadRequest(reader));
        }

        return Ok(solicitudes);
    }

    // =====================================================
    // F.4 - DETALLE DE UNA SOLICITUD PENDIENTE
    // =====================================================

    [HttpGet("{solicitudId:long}/detail")]
    public async Task<IActionResult> GetDetail(
        long solicitudId,
        CancellationToken cancellationToken)
    {
        if (!User.HasClaim("amr", "mfa"))
        {
            return Forbid();
        }

        if (solicitudId <= 0)
        {
            return BadRequest(
                new
                {
                    code = "Attendance.RequestInvalid",
                    message = "El identificador no es valido."
                });
        }

        const string headerSql = """
            SELECT
                sr.SolicitudRegistroAsistenciaRetroactivaId,
                sr.GradoSeccionCicloId,
                sr.FechaAsistencia,
                g.Nombre AS Grado,
                sec.Nombre AS Seccion,
                COALESCE(
                    NULLIF(u.UserName, N''),
                    N'Usuario no disponible'
                ) AS Maestro,
                sr.Motivo,
                sr.SolicitadoEnUtc,
                (
                    SELECT COUNT_BIG(*)
                    FROM dbo.DetalleSolicitudAsistenciaRetroactiva AS d
                    WHERE d.SolicitudRegistroAsistenciaRetroactivaId =
                          sr.SolicitudRegistroAsistenciaRetroactivaId
                ) AS TotalDetalles
            FROM dbo.SolicitudRegistroAsistenciaRetroactiva AS sr
            INNER JOIN dbo.GradoSeccionCiclo AS gsc
                ON gsc.GradoSeccionCicloId =
                   sr.GradoSeccionCicloId
            INNER JOIN dbo.Grado AS g
                ON g.GradoId = gsc.GradoId
            INNER JOIN dbo.Seccion AS sec
                ON sec.SeccionId = gsc.SeccionId
            LEFT JOIN dbo.Usuarios AS u
                ON u.Id = sr.SolicitadoPorUsuarioId
            WHERE sr.SolicitudRegistroAsistenciaRetroactivaId =
                  @SolicitudId
              AND sr.EstadoSolicitud = 'PENDIENTE';
            """;

        const string detailSql = """
            SELECT
                d.InscripcionEstudianteId,
                COALESCE(
                    NULLIF(
                        LTRIM(RTRIM(
                            CONCAT(p.Nombres, N' ', p.Apellidos)
                        )),
                        N''
                    ),
                    N'Estudiante no disponible'
                ) AS NombreCompleto,
                e.CodigoMineduc,
                d.Estado,
                d.Observacion
            FROM dbo.DetalleSolicitudAsistenciaRetroactiva AS d
            LEFT JOIN dbo.InscripcionEstudiante AS ie
                ON ie.InscripcionEstudianteId =
                   d.InscripcionEstudianteId
            LEFT JOIN dbo.Estudiante AS e
                ON e.EstudianteId = ie.EstudianteId
            LEFT JOIN dbo.Persona AS p
                ON p.PersonaId = e.PersonaId
            WHERE d.SolicitudRegistroAsistenciaRetroactivaId =
                  @SolicitudId
            ORDER BY
                p.Apellidos,
                p.Nombres,
                d.InscripcionEstudianteId;
            """;

        await using var connection =
            new SqlConnection(GetConnectionString());

        await connection.OpenAsync(cancellationToken);

        SecretaryAttendanceRequestReadModel? solicitud = null;

        await using (var command =
            new SqlCommand(headerSql, connection))
        {
            AddRequestId(command, solicitudId);

            await using var reader =
                await command.ExecuteReaderAsync(
                    cancellationToken);

            if (await reader.ReadAsync(cancellationToken))
            {
                solicitud = ReadRequest(reader);
            }
        }

        if (solicitud is null)
        {
            return NotFound(
                new
                {
                    code = "Attendance.PendingRequestNotFound",
                    message =
                        "No existe una solicitud pendiente con ese identificador."
                });
        }

        var detalle =
            new List<SecretaryAttendanceStudentReadModel>();

        await using (var command =
            new SqlCommand(detailSql, connection))
        {
            AddRequestId(command, solicitudId);

            await using var reader =
                await command.ExecuteReaderAsync(
                    cancellationToken);

            while (await reader.ReadAsync(cancellationToken))
            {
                detalle.Add(
                    new SecretaryAttendanceStudentReadModel(
                        reader.GetInt64(0),
                        reader.GetString(1),
                        reader.IsDBNull(2)
                            ? null
                            : reader.GetString(2),
                        reader.GetString(3),
                        reader.IsDBNull(4)
                            ? null
                            : reader.GetString(4)
                    ));
            }
        }

        return Ok(
            new SecretaryAttendanceRequestDetailReadModel(
                solicitud,
                detalle));
    }

    private string GetConnectionString()
    {
        return _db.Database.GetConnectionString()
            ?? throw new InvalidOperationException(
                "No existe la conexion SQL Server.");
    }

    private static void AddRequestId(
        SqlCommand command,
        long solicitudId)
    {
        command.Parameters.Add(
            new SqlParameter(
                "@SolicitudId",
                SqlDbType.BigInt)
            {
                Value = solicitudId
            });
    }

    private static SecretaryAttendanceRequestReadModel
        ReadRequest(SqlDataReader reader)
    {
        return new SecretaryAttendanceRequestReadModel(
            reader.GetInt64(0),
            reader.GetInt64(1),
            DateOnly.FromDateTime(reader.GetDateTime(2)),
            reader.GetString(3),
            reader.GetString(4),
            reader.GetString(5),
            reader.GetString(6),
            DateTime.SpecifyKind(
                reader.GetDateTime(7),
                DateTimeKind.Utc),
            reader.GetInt64(8)
        );
    }
}

public sealed record SecretaryAttendanceRequestReadModel(
    long SolicitudId,
    long GradoSeccionCicloId,
    DateOnly FechaAsistencia,
    string Grado,
    string Seccion,
    string Maestro,
    string Motivo,
    DateTime SolicitadoEnUtc,
    long TotalDetalles
);

public sealed record SecretaryAttendanceStudentReadModel(
    long InscripcionEstudianteId,
    string NombreCompleto,
    string? CodigoMineduc,
    string Estado,
    string? Observacion
);

public sealed record SecretaryAttendanceRequestDetailReadModel(
    SecretaryAttendanceRequestReadModel Solicitud,
    IReadOnlyList<SecretaryAttendanceStudentReadModel> Detalle
);