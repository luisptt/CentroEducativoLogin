using System.Data;
using CentroEducativo.Identity.Api.Domain.Constants;
using CentroEducativo.Identity.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace CentroEducativo.Identity.Api.Controllers;

[ApiController]
[Route("api/attendance/correction-requests")]
[Authorize(Roles = ApplicationRoles.Secretary)]
public sealed class SecretaryAttendanceCorrectionReadController
    : ControllerBase
{
    private readonly ApplicationDbContext _db;

    public SecretaryAttendanceCorrectionReadController(
        ApplicationDbContext db)
    {
        _db = db;
    }

    // =====================================================
    // G.6 - LISTADO DE CORRECCIONES PENDIENTES
    // =====================================================

    [HttpGet("pending")]
    public async Task<IActionResult> GetPending(
        CancellationToken cancellationToken)
    {
        if (!User.HasClaim("amr", "mfa"))
        {
            return Forbid();
        }

        var solicitudes = await ConsultarAsync(
            null,
            cancellationToken);

        return Ok(solicitudes);
    }

    // =====================================================
    // G.6 - DETALLE DE UNA CORRECCION PENDIENTE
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
            return BadRequest(new
            {
                code = "Attendance.CorrectionRequestInvalid",
                message = "La solicitud indicada no es valida."
            });
        }

        var solicitudes = await ConsultarAsync(
            solicitudId,
            cancellationToken);

        var solicitud = solicitudes.FirstOrDefault();

        if (solicitud is null)
        {
            return NotFound(new
            {
                code = "Attendance.PendingCorrectionNotFound",
                message =
                    "No existe una correccion pendiente con ese identificador."
            });
        }

        return Ok(solicitud);
    }

    // =====================================================
    // CONSULTA SQL PARAMETRIZADA
    // =====================================================

    private async Task<List<SecretaryCorrectionReadModel>>
        ConsultarAsync(
            long? solicitudId,
            CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT TOP (100)
                s.SolicitudCorreccionAsistenciaEstudianteId,
                s.AsistenciaEstudianteId,
                s.Fecha,
                s.EstadoActual,
                s.ObservacionActual,
                s.EstadoSolicitado,
                s.ObservacionSolicitada,
                s.Motivo,
                s.EstadoSolicitud,
                s.SolicitadoEnUtc,

                COALESCE(
                    NULLIF(u.UserName, N''),
                    N'Usuario no disponible'
                ) AS Maestro,

                COALESCE(
                    NULLIF(
                        LTRIM(RTRIM(
                            CONCAT(p.Nombres, N' ', p.Apellidos)
                        )),
                        N''
                    ),
                    N'Estudiante no disponible'
                ) AS Estudiante,

                e.CodigoMineduc,

                grupo.GradoSeccionCicloId,
                grupo.Grado,
                grupo.Seccion,

                a.Estado AS EstadoOficialVigente,
                a.Observacion AS ObservacionOficialVigente

            FROM dbo.SolicitudCorreccionAsistenciaEstudiante AS s

            LEFT JOIN dbo.Usuarios AS u
                ON u.Id = s.SolicitadoPorUsuarioId

            LEFT JOIN dbo.AsistenciaEstudiante AS a
                ON a.AsistenciaEstudianteId =
                   s.AsistenciaEstudianteId

            LEFT JOIN dbo.InscripcionEstudiante AS ie
                ON ie.InscripcionEstudianteId =
                   a.InscripcionEstudianteId

            LEFT JOIN dbo.Estudiante AS e
                ON e.EstudianteId = ie.EstudianteId

            LEFT JOIN dbo.Persona AS p
                ON p.PersonaId = e.PersonaId

            OUTER APPLY
            (
                SELECT TOP (1)
                    gsc.GradoSeccionCicloId,
                    g.Nombre AS Grado,
                    sec.Nombre AS Seccion

                FROM dbo.GradoSeccionCiclo AS gsc

                INNER JOIN dbo.Grado AS g
                    ON g.GradoId = gsc.GradoId

                INNER JOIN dbo.Seccion AS sec
                    ON sec.SeccionId = gsc.SeccionId

                WHERE gsc.CicloEscolarId = ie.CicloEscolarId
                  AND gsc.GradoId = ie.GradoId
                  AND gsc.SeccionId = ie.SeccionId

                ORDER BY gsc.GradoSeccionCicloId
            ) AS grupo

            WHERE s.EstadoSolicitud = 'PENDIENTE'
              AND (
                  @SolicitudId IS NULL
                  OR s.SolicitudCorreccionAsistenciaEstudianteId =
                     @SolicitudId
              )

            ORDER BY
                s.SolicitadoEnUtc ASC,
                s.SolicitudCorreccionAsistenciaEstudianteId ASC;
            """;

        string connectionString =
            _db.Database.GetConnectionString()
            ?? throw new InvalidOperationException(
                "No existe la conexion SQL Server.");

        var solicitudes =
            new List<SecretaryCorrectionReadModel>();

        await using var connection =
            new SqlConnection(connectionString);

        await connection.OpenAsync(cancellationToken);

        await using var command =
            new SqlCommand(sql, connection);

        command.Parameters.Add(
            new SqlParameter(
                "@SolicitudId",
                SqlDbType.BigInt)
            {
                Value = solicitudId.HasValue
                    ? solicitudId.Value
                    : DBNull.Value
            });

        await using var reader =
            await command.ExecuteReaderAsync(
                cancellationToken);

        while (await reader.ReadAsync(cancellationToken))
        {
            solicitudes.Add(
                new SecretaryCorrectionReadModel(
                    reader.GetInt64(0),
                    reader.GetInt64(1),
                    DateOnly.FromDateTime(reader.GetDateTime(2)),
                    reader.GetString(3),
                    reader.IsDBNull(4)
                        ? null
                        : reader.GetString(4),
                    reader.GetString(5),
                    reader.IsDBNull(6)
                        ? null
                        : reader.GetString(6),
                    reader.GetString(7),
                    reader.GetString(8),
                    DateTime.SpecifyKind(
                        reader.GetDateTime(9),
                        DateTimeKind.Utc),
                    reader.GetString(10),
                    reader.GetString(11),
                    reader.IsDBNull(12)
                        ? null
                        : reader.GetString(12),
                    reader.IsDBNull(13)
                        ? null
                        : reader.GetInt64(13),
                    reader.IsDBNull(14)
                        ? null
                        : reader.GetString(14),
                    reader.IsDBNull(15)
                        ? null
                        : reader.GetString(15),
                    reader.IsDBNull(16)
                        ? null
                        : reader.GetString(16),
                    reader.IsDBNull(17)
                        ? null
                        : reader.GetString(17)
                ));
        }

        return solicitudes;
    }
}

public sealed record SecretaryCorrectionReadModel(
    long SolicitudId,
    long AsistenciaEstudianteId,
    DateOnly Fecha,
    string EstadoActual,
    string? ObservacionActual,
    string EstadoSolicitado,
    string? ObservacionSolicitada,
    string Motivo,
    string EstadoSolicitud,
    DateTime SolicitadoEnUtc,
    string Maestro,
    string Estudiante,
    string? CodigoMineduc,
    long? GradoSeccionCicloId,
    string? Grado,
    string? Seccion,
    string? EstadoOficialVigente,
    string? ObservacionOficialVigente
);