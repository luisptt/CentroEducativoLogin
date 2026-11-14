using System.Data;
using System.Security.Claims;
using System.Text.Json;
using CentroEducativo.Identity.Api.Domain.Constants;
using CentroEducativo.Identity.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace CentroEducativo.Identity.Api.Controllers;

[ApiController]
[Route("api/attendance")]
public sealed class StudentAttendanceOperationsController(ApplicationDbContext db) : ControllerBase
{
    [HttpPost("daily")]
    [Authorize(Roles = ApplicationRoles.Teacher)]
    public async Task<IActionResult> Registrar(DailyRequest input, CancellationToken ct)
    {
        if (!TryActor(out var actor)) return Unauthorized();

        var hoy = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(-6));
        if (input.Fecha != hoy || input.GrupoId <= 0 || input.Detalle is not { Length: > 0 })
            return BadRequest(new { message = "Indique un grupo y un lote de asistencia para hoy en Guatemala." });

        var detalle = JsonSerializer.Serialize(input.Detalle, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        await using var connection = NuevaConexion();
        await connection.OpenAsync(ct);
        await using var command = Procedimiento(connection, "dbo.SP_RegistrarAsistenciaEstudiantilDelDia");
        AgregarActor(command, actor, input.Fecha);
        command.Parameters.Add("@GrupoId", SqlDbType.BigInt).Value = input.GrupoId;
        command.Parameters.Add("@DetalleJson", SqlDbType.NVarChar, -1).Value = detalle;

        try
        {
            await using var reader = await command.ExecuteReaderAsync(ct);
            if (!await reader.ReadAsync(ct))
                return Problem("El procedimiento no devolvió el resultado del registro.");

            return Ok(new
            {
                grupoId = reader.GetInt64(0),
                fecha = DateOnly.FromDateTime(reader.GetDateTime(1)),
                registros = reader.GetInt32(2)
            });
        }
        catch (SqlException error) when (error.Number is >= 56301 and <= 56305)
        {
            return StatusCode(error.Number switch
            {
                56303 => 403,
                56305 => 409,
                _ => 400
            }, new { message = error.Message });
        }
    }

    [HttpGet("direct-corrections/{id:long}")]
    [Authorize(Roles = ApplicationRoles.Secretary)]
    public async Task<IActionResult> Consultar(long id, DateOnly fecha, CancellationToken ct)
    {
        if (!TryActor(out var actor)) return Unauthorized();
        if (id <= 0 || fecha == default)
            return BadRequest(new { message = "Indique el registro y la fecha de asistencia." });

        await using var connection = NuevaConexion();
        await connection.OpenAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SET NOCOUNT ON;

            SELECT CAST(CASE WHEN EXISTS (
                SELECT 1
                FROM dbo.Usuarios AS u
                JOIN dbo.UsuarioRoles AS ur ON ur.UserId = u.Id
                JOIN dbo.Roles AS r ON r.Id = ur.RoleId
                WHERE u.Id = @Actor AND u.Activo = 1 AND r.Name = N'Secretaria'
            ) THEN 1 ELSE 0 END AS bit) AS Autorizado;

            SELECT a.Estado, a.Observacion, a.Version,
                   CONCAT(p.Nombres, N' ', p.Apellidos) AS Estudiante
            FROM dbo.AsistenciaEstudiante AS a
            JOIN dbo.InscripcionEstudiante AS i ON i.InscripcionEstudianteId = a.InscripcionEstudianteId
            JOIN dbo.Estudiante AS e ON e.EstudianteId = i.EstudianteId
            JOIN dbo.Persona AS p ON p.PersonaId = e.PersonaId
            WHERE a.Fecha = @Fecha AND a.AsistenciaEstudianteId = @Id
              AND EXISTS (
                  SELECT 1
                  FROM dbo.Usuarios AS u
                  JOIN dbo.UsuarioRoles AS ur ON ur.UserId = u.Id
                  JOIN dbo.Roles AS r ON r.Id = ur.RoleId
                  WHERE u.Id = @Actor AND u.Activo = 1 AND r.Name = N'Secretaria'
              );

            SELECT h.CorreccionDirectaId, h.EstadoAnterior, h.ObservacionAnterior,
                   h.EstadoNuevo, h.ObservacionNueva, h.Motivo,
                   ejecutor.UserName, autorizador.UserName, h.CorregidoEnUtc
            FROM dbo.CorreccionDirectaAsistenciaEstudiante AS h
            JOIN dbo.Usuarios AS ejecutor ON ejecutor.Id = h.EjecutadoPorUsuarioId
            JOIN dbo.Usuarios AS autorizador ON autorizador.Id = h.AutorizadoPorUsuarioId
            WHERE h.Fecha = @Fecha AND h.AsistenciaEstudianteId = @Id
              AND EXISTS (
                  SELECT 1
                  FROM dbo.Usuarios AS u
                  JOIN dbo.UsuarioRoles AS ur ON ur.UserId = u.Id
                  JOIN dbo.Roles AS r ON r.Id = ur.RoleId
                  WHERE u.Id = @Actor AND u.Activo = 1 AND r.Name = N'Secretaria'
              )
            ORDER BY h.CorregidoEnUtc DESC, h.CorreccionDirectaId DESC;
            """;
        command.Parameters.Add("@Actor", SqlDbType.UniqueIdentifier).Value = actor;
        command.Parameters.Add("@Fecha", SqlDbType.Date).Value = fecha.ToDateTime(TimeOnly.MinValue);
        command.Parameters.Add("@Id", SqlDbType.BigInt).Value = id;

        await using var reader = await command.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct) || !reader.GetBoolean(0)) return Forbid();

        if (!await reader.NextResultAsync(ct) || !await reader.ReadAsync(ct))
            return NotFound(new { message = "No se encontró la asistencia en esa fecha." });

        var estado = reader.GetString(0);
        var observacion = Texto(reader, 1);
        var version = Convert.ToBase64String(reader.GetFieldValue<byte[]>(2));
        var estudiante = reader.GetString(3);
        var historial = new List<object>();

        if (await reader.NextResultAsync(ct))
        {
            while (await reader.ReadAsync(ct))
            {
                historial.Add(new
                {
                    correccionDirectaId = reader.GetInt64(0),
                    estadoAnterior = reader.GetString(1),
                    observacionAnterior = Texto(reader, 2),
                    estadoNuevo = reader.GetString(3),
                    observacionNueva = Texto(reader, 4),
                    motivo = reader.GetString(5),
                    ejecutadoPor = Texto(reader, 6),
                    autorizadoPor = Texto(reader, 7),
                    corregidoEnUtc = DateTime.SpecifyKind(reader.GetDateTime(8), DateTimeKind.Utc)
                });
            }
        }

        return Ok(new { asistenciaEstudianteId = id, fecha, estudiante, estado, observacion, version, historial });
    }

    [HttpPost("direct-corrections/{id:long}")]
    [Authorize(Roles = ApplicationRoles.Secretary)]
    public async Task<IActionResult> Corregir(long id, CorrectionRequest input, CancellationToken ct)
    {
        if (!TryActor(out var actor)) return Unauthorized();

        var estado = input.EstadoNuevo?.Trim().ToUpperInvariant();
        var observacion = input.ObservacionNueva?.Trim();
        var motivo = input.Motivo?.Trim();

        if (id <= 0 || input.Fecha == default || input.Version is not { Length: 8 }
            || estado is null || estado.Length > 24 || observacion?.Length > 500
            || string.IsNullOrEmpty(motivo) || motivo.Length > 500)
            return BadRequest(new { message = "Revise la fecha, versión, estado, observación y motivo." });

        await using var connection = NuevaConexion();
        await connection.OpenAsync(ct);
        await using var command = Procedimiento(connection, "dbo.SP_CorregirAsistenciaEstudiantilDirecta");
        AgregarActor(command, actor, input.Fecha);
        command.Parameters.Add("@AsistenciaId", SqlDbType.BigInt).Value = id;
        command.Parameters.Add("@VersionEsperada", SqlDbType.Binary, 8).Value = input.Version;
        command.Parameters.Add("@EstadoNuevo", SqlDbType.VarChar, 24).Value = estado;
        command.Parameters.Add("@ObservacionNueva", SqlDbType.NVarChar, 500).Value =
            (object?)observacion ?? DBNull.Value;
        command.Parameters.Add("@Motivo", SqlDbType.NVarChar, 500).Value = motivo;

        try
        {
            await using var reader = await command.ExecuteReaderAsync(ct);
            if (!await reader.ReadAsync(ct))
                return Problem("El procedimiento no devolvió la corrección.");

            return Ok(new
            {
                correccionDirectaId = reader.GetInt64(0),
                asistenciaEstudianteId = reader.GetInt64(1),
                fecha = DateOnly.FromDateTime(reader.GetDateTime(2)),
                estado = reader.GetString(3),
                version = Convert.ToBase64String(reader.GetFieldValue<byte[]>(4))
            });
        }
        catch (SqlException error) when (error.Number is >= 56311 and <= 56315)
        {
            return StatusCode(error.Number switch
            {
                56312 => 403,
                56313 => 404,
                56314 => 409,
                _ => 400
            }, new { message = error.Message });
        }
    }

    private SqlConnection NuevaConexion() => new(db.Database.GetConnectionString()
        ?? throw new InvalidOperationException("No existe la conexión a SQL Server."));

    private static SqlCommand Procedimiento(SqlConnection connection, string nombre)
    {
        var command = connection.CreateCommand();
        command.CommandType = CommandType.StoredProcedure;
        command.CommandText = nombre;
        return command;
    }

    private void AgregarActor(SqlCommand command, Guid actor, DateOnly fecha)
    {
        var correlationId = HttpContext.TraceIdentifier;
        command.Parameters.Add("@ActorUsuarioId", SqlDbType.UniqueIdentifier).Value = actor;
        command.Parameters.Add("@Fecha", SqlDbType.Date).Value = fecha.ToDateTime(TimeOnly.MinValue);
        command.Parameters.Add("@CorrelationId", SqlDbType.VarChar, 100).Value =
            correlationId.Length is > 0 and <= 100 ? correlationId : Guid.NewGuid().ToString("N");
    }

    private bool TryActor(out Guid actor) =>
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? User.FindFirstValue("sub"), out actor);

    private static string? Texto(SqlDataReader reader, int index) =>
        reader.IsDBNull(index) ? null : reader.GetString(index);

    public sealed record DailyRequest(long GrupoId, DateOnly Fecha, DailyDetail[]? Detalle);
    public sealed record DailyDetail(long InscripcionId, string? Estado, string? Observacion);
    public sealed record CorrectionRequest(
        DateOnly Fecha, byte[]? Version, string? EstadoNuevo, string? ObservacionNueva, string? Motivo);
}
