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
[Route("api/attendance/correction-requests")]
[Authorize(Roles =
    ApplicationRoles.Teacher + "," +
    ApplicationRoles.Secretary + "," +
    ApplicationRoles.Director + "," +
    ApplicationRoles.Administrator)]
public sealed class AttendanceCorrectionHistoryController : ControllerBase
{
    private readonly ApplicationDbContext _db;

    public AttendanceCorrectionHistoryController(ApplicationDbContext db)
    {
        _db = db;
    }

    [HttpGet("history")]
    public async Task<IActionResult> GetHistory(
        [FromQuery] string? estado = null,
        [FromQuery] int limite = 50,
        CancellationToken cancellationToken = default)
    {
        if (!User.HasClaim("amr", "mfa"))
            return Forbid();

        if (!TryGetUserId(out Guid actorUserId))
            return Unauthorized();

        if (limite < 1 || limite > 100)
        {
            return BadRequest(new
            {
                code = "Attendance.InvalidHistoryLimit",
                message = "El limite debe estar entre 1 y 100."
            });
        }

        string? estadoNormalizado =
            string.IsNullOrWhiteSpace(estado)
                ? null
                : estado.Trim().ToUpperInvariant();

        if (estadoNormalizado is not null &&
            estadoNormalizado is not (
                "PENDIENTE" or "APROBADA" or "RECHAZADA"))
        {
            return BadRequest(new
            {
                code = "Attendance.InvalidHistoryState",
                message = "El estado solicitado no es valido."
            });
        }

        var resultado = await ConsultarAsync(
            actorUserId,
            PuedeVerTodas(),
            null,
            estadoNormalizado,
            limite,
            cancellationToken);

        return Ok(resultado);
    }

    [HttpGet("history/{solicitudId:long}")]
    public async Task<IActionResult> GetHistoryDetail(
        long solicitudId,
        CancellationToken cancellationToken)
    {
        if (!User.HasClaim("amr", "mfa"))
            return Forbid();

        if (!TryGetUserId(out Guid actorUserId))
            return Unauthorized();

        if (solicitudId <= 0)
        {
            return BadRequest(new
            {
                code = "Attendance.CorrectionRequestInvalid",
                message = "La solicitud indicada no es valida."
            });
        }

        var resultado = await ConsultarAsync(
            actorUserId,
            PuedeVerTodas(),
            solicitudId,
            null,
            1,
            cancellationToken);

        var solicitud = resultado.FirstOrDefault();

        if (solicitud is null)
        {
            return NotFound(new
            {
                code = "Attendance.CorrectionHistoryNotFound",
                message = "No existe una solicitud accesible con ese identificador."
            });
        }

        return Ok(solicitud);
    }

    private bool TryGetUserId(out Guid actorUserId)
    {
        string? userId =
            User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? User.FindFirstValue("sub");

        return Guid.TryParse(userId, out actorUserId);
    }

    private bool PuedeVerTodas()
    {
        return
            User.IsInRole(ApplicationRoles.Secretary) ||
            User.IsInRole(ApplicationRoles.Director) ||
            User.IsInRole(ApplicationRoles.Administrator);
    }

    private async Task<List<AttendanceCorrectionHistoryModel>> ConsultarAsync(
        Guid actorUserId,
        bool puedeVerTodas,
        long? solicitudId,
        string? estado,
        int limite,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT TOP (@Limite)
                s.SolicitudCorreccionAsistenciaEstudianteId,
                s.AsistenciaEstudianteId,
                s.Fecha,
                s.EstadoActual,
                s.EstadoSolicitado,
                s.EstadoSolicitud,
                s.ObservacionActual,
                s.ObservacionSolicitada,
                s.Motivo,
                s.SolicitadoEnUtc,
                s.ResueltoEnUtc,
                s.ComentarioResolucion,

                COALESCE(
                    NULLIF(maestro.UserName, N''),
                    N'Usuario no disponible'
                ) AS Maestro,

                responsable.UserName AS ResueltoPor,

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

                a.Estado AS EstadoOficialVigente,
                a.Observacion AS ObservacionOficialVigente

            FROM dbo.SolicitudCorreccionAsistenciaEstudiante AS s

            LEFT JOIN dbo.Usuarios AS maestro
                ON maestro.Id = s.SolicitadoPorUsuarioId

            LEFT JOIN dbo.Usuarios AS responsable
                ON responsable.Id = s.ResueltoPorUsuarioId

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

            WHERE
                (
                    @PuedeVerTodas = 1
                    OR s.SolicitadoPorUsuarioId = @ActorUserId
                )
                AND
                (
                    @SolicitudId IS NULL
                    OR s.SolicitudCorreccionAsistenciaEstudianteId =
                       @SolicitudId
                )
                AND
                (
                    @Estado IS NULL
                    OR s.EstadoSolicitud = @Estado
                )

            ORDER BY
                s.SolicitadoEnUtc DESC,
                s.SolicitudCorreccionAsistenciaEstudianteId DESC;
            """;

        string connectionString =
            _db.Database.GetConnectionString()
            ?? throw new InvalidOperationException(
                "No existe conexion SQL Server.");

        var resultado =
            new List<AttendanceCorrectionHistoryModel>();

        await using var connection =
            new SqlConnection(connectionString);

        await connection.OpenAsync(cancellationToken);

        await using var command = new SqlCommand(sql, connection);

        command.Parameters.Add(
            new SqlParameter("@Limite", SqlDbType.Int)
            {
                Value = limite
            });

        command.Parameters.Add(
            new SqlParameter("@PuedeVerTodas", SqlDbType.Bit)
            {
                Value = puedeVerTodas
            });

        command.Parameters.Add(
            new SqlParameter("@ActorUserId", SqlDbType.UniqueIdentifier)
            {
                Value = actorUserId
            });

        command.Parameters.Add(
            new SqlParameter("@SolicitudId", SqlDbType.BigInt)
            {
                Value = solicitudId.HasValue
                    ? solicitudId.Value
                    : DBNull.Value
            });

        command.Parameters.Add(
            new SqlParameter("@Estado", SqlDbType.VarChar, 12)
            {
                Value = estado is null ? DBNull.Value : estado
            });

        await using var reader =
            await command.ExecuteReaderAsync(cancellationToken);

        while (await reader.ReadAsync(cancellationToken))
        {
            resultado.Add(new AttendanceCorrectionHistoryModel(
                reader.GetInt64(0),
                reader.GetInt64(1),
                DateOnly.FromDateTime(reader.GetDateTime(2)),
                reader.GetString(3),
                reader.GetString(4),
                reader.GetString(5),
                reader.IsDBNull(6) ? null : reader.GetString(6),
                reader.IsDBNull(7) ? null : reader.GetString(7),
                reader.GetString(8),
                DateTime.SpecifyKind(
                    reader.GetDateTime(9),
                    DateTimeKind.Utc),
                reader.IsDBNull(10)
                    ? null
                    : DateTime.SpecifyKind(
                        reader.GetDateTime(10),
                        DateTimeKind.Utc),
                reader.IsDBNull(11) ? null : reader.GetString(11),
                reader.GetString(12),
                reader.IsDBNull(13) ? null : reader.GetString(13),
                reader.GetString(14),
                reader.IsDBNull(15) ? null : reader.GetString(15),
                reader.IsDBNull(16) ? null : reader.GetString(16),
                reader.IsDBNull(17) ? null : reader.GetString(17)
            ));
        }

        return resultado;
    }
}

public sealed record AttendanceCorrectionHistoryModel(
    long SolicitudId,
    long AsistenciaEstudianteId,
    DateOnly Fecha,
    string EstadoActual,
    string EstadoSolicitado,
    string EstadoSolicitud,
    string? ObservacionActual,
    string? ObservacionSolicitada,
    string Motivo,
    DateTime SolicitadoEnUtc,
    DateTime? ResueltoEnUtc,
    string? ComentarioResolucion,
    string Maestro,
    string? ResueltoPor,
    string Estudiante,
    string? CodigoMineduc,
    string? EstadoOficialVigente,
    string? ObservacionOficialVigente);
