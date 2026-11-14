using System.Data;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using CentroEducativo.Identity.Api.Domain.Constants;
using CentroEducativo.Identity.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace CentroEducativo.Identity.Api.Controllers;

[ApiController]
[Route("api/mis-clases")]
[Authorize(Roles = ApplicationRoles.Teacher)]
public sealed class MisClasesController(ApplicationDbContext db) : ControllerBase
{
    private const string ClasesAutorizadas = """
        ;WITH Clases AS
        (
            SELECT hc.HorarioCursoId, hc.OfertaCursoId, c.Nombre AS Curso,
                   h.GradoSeccionCicloId, g.CicloEscolarId, g.GradoId, g.SeccionId,
                   d.PersonalId AS DocenteId, s.SesionClaseId, s.Estado
            FROM dbo.HorarioCurso AS hc
            JOIN dbo.HorarioAcademico AS h ON h.HorarioAcademicoId = hc.HorarioAcademicoId
            JOIN dbo.OfertaCurso AS oc ON oc.OfertaCursoId = hc.OfertaCursoId
                AND oc.GradoSeccionCicloId = h.GradoSeccionCicloId
            JOIN dbo.Curso AS c ON c.CursoId = oc.CursoId
            JOIN dbo.GradoSeccionCiclo AS g ON g.GradoSeccionCicloId = h.GradoSeccionCicloId
            JOIN dbo.CicloEscolar AS ce ON ce.CicloEscolarId = g.CicloEscolarId
            JOIN dbo.PersonalInstitucional AS pi ON pi.UsuarioId = @Actor AND pi.Activo = 1
            JOIN dbo.Docente AS d ON d.PersonalId = pi.PersonalId
            JOIN dbo.Usuarios AS u ON u.Id = pi.UsuarioId AND u.Activo = 1
            LEFT JOIN dbo.SesionClase AS s
                ON s.HorarioCursoId = hc.HorarioCursoId AND s.Fecha = @Fecha
            WHERE h.Estado IN ('PUBLICADO', 'ARCHIVADO')
              AND @Fecha BETWEEN ce.FechaInicio AND ce.FechaFin
              AND @Fecha >= h.VigenteDesde
              AND (h.VigenteHasta IS NULL OR @Fecha <= h.VigenteHasta)
              AND hc.DiaSemana =
                  ((DATEDIFF(day, CONVERT(date, '19000101', 112), @Fecha) % 7 + 7) % 7) + 1
              AND (s.SesionClaseId IS NULL OR s.DocenteId = d.PersonalId)
              AND EXISTS (
                  SELECT 1
                  FROM dbo.AsignacionDocenteCurso AS ad
                  WHERE ad.OfertaCursoId = oc.OfertaCursoId AND ad.DocenteId = d.PersonalId
                    AND @Fecha >= ad.VigenteDesde
                    AND (ad.VigenteHasta IS NULL OR @Fecha <= ad.VigenteHasta)
              )
              AND EXISTS (
                  SELECT 1
                  FROM dbo.UsuarioRoles AS ur
                  JOIN dbo.Roles AS r ON r.Id = ur.RoleId
                  WHERE ur.UserId = u.Id AND r.Name = N'Maestro'
              )
        )
        """;

    [HttpGet]
    public async Task<IActionResult> Listar(DateOnly fecha, CancellationToken ct)
    {
        if (!TryGetActor(out var actor)) return Unauthorized();
        if (!FechaValida(fecha)) return FechaInvalida();

        const string sql = ClasesAutorizadas + """

            SELECT HorarioCursoId AS horarioCursoId, OfertaCursoId AS ofertaCursoId,
                   Curso AS curso, GradoSeccionCicloId AS grupoId, @Fecha AS fecha,
                   SesionClaseId AS sesionClaseId, Estado AS estado
            FROM Clases
            ORDER BY Curso, HorarioCursoId
            FOR JSON PATH, INCLUDE_NULL_VALUES;
            """;

        return Ok(await LeerJson(sql, actor, fecha, null, ct));
    }

    [HttpGet("{horarioCursoId:long}")]
    public async Task<IActionResult> Detalle(
        long horarioCursoId, DateOnly fecha, CancellationToken ct)
    {
        if (!TryGetActor(out var actor)) return Unauthorized();
        if (!FechaValida(fecha)) return FechaInvalida();

        const string sql = ClasesAutorizadas + """

            SELECT c.HorarioCursoId AS horarioCursoId, c.Curso AS curso, @Fecha AS fecha,
                   c.SesionClaseId AS sesionClaseId, c.Estado AS estado,
                   JSON_QUERY((
                       SELECT i.InscripcionEstudianteId AS inscripcionId,
                              CONCAT(p.Nombres, N' ', p.Apellidos) AS nombre
                       FROM dbo.InscripcionEstudiante AS i
                       JOIN dbo.Estudiante AS e ON e.EstudianteId = i.EstudianteId
                       JOIN dbo.Persona AS p ON p.PersonaId = e.PersonaId
                       WHERE i.CicloEscolarId = c.CicloEscolarId AND i.GradoId = c.GradoId
                         AND i.SeccionId = c.SeccionId AND i.FechaInscripcion <= @Fecha
                         AND i.Estado IN ('ACTIVA', 'COMPLETADA')
                       ORDER BY p.Apellidos, p.Nombres, i.InscripcionEstudianteId
                       FOR JSON PATH
                   )) AS estudiantes,
                   JSON_QUERY((
                       SELECT a.ActividadClaseId AS actividadId, a.Tipo AS tipo,
                              a.Titulo AS titulo, a.Descripcion AS descripcion
                       FROM dbo.ActividadClase AS a WHERE a.SesionClaseId = c.SesionClaseId
                       ORDER BY a.ActividadClaseId FOR JSON PATH
                   )) AS actividades,
                   JSON_QUERY((
                       SELECT i.IncidenciaAcademicaId AS incidenciaId,
                              i.InscripcionEstudianteId AS inscripcionId,
                              i.Descripcion AS descripcion
                       FROM dbo.IncidenciaAcademica AS i WHERE i.SesionClaseId = c.SesionClaseId
                       ORDER BY i.IncidenciaAcademicaId FOR JSON PATH, INCLUDE_NULL_VALUES
                   )) AS incidencias
            FROM Clases AS c
            WHERE c.HorarioCursoId = @HorarioCursoId
            FOR JSON PATH, INCLUDE_NULL_VALUES;
            """;

        var filas = await LeerJson(sql, actor, fecha, horarioCursoId, ct);
        if (filas.GetArrayLength() == 0)
            return NotFound(new { message = "La clase no está disponible para esa fecha." });

        return Ok(filas[0]);
    }

    [HttpPost("{horarioCursoId:long}/sesion")]
    public async Task<IActionResult> Gestionar(
        long horarioCursoId, [FromBody] SesionRequest request, CancellationToken ct)
    {
        if (!TryGetActor(out var actor)) return Unauthorized();
        if (!FechaValida(request.Fecha)) return FechaInvalida();

        var accion = request.Accion?.Trim().ToUpperInvariant();
        var tipo = request.Tipo?.Trim().ToUpperInvariant();
        var titulo = request.Titulo?.Trim();
        var descripcion = request.Descripcion?.Trim();

        if (horarioCursoId <= 0 || accion is not ("ABRIR" or "ACTIVIDAD" or "INCIDENCIA" or "CERRAR")
            || tipo?.Length > 20 || titulo?.Length > 180 || request.InscripcionId is <= 0)
            return BadRequest(new { message = "Revise la clase y los datos de la operación." });

        var correlation = HttpContext.TraceIdentifier;
        await using var connection = NuevaConexion();
        try
        {
            await connection.OpenAsync(ct);
            await using var command = connection.CreateCommand();
            command.CommandType = CommandType.StoredProcedure;
            command.CommandText = "dbo.SP_GestionarSesionClase";
            command.Parameters.Add("@ActorUsuarioId", SqlDbType.UniqueIdentifier).Value = actor;
            command.Parameters.Add("@HorarioCursoId", SqlDbType.BigInt).Value = horarioCursoId;
            command.Parameters.Add("@Fecha", SqlDbType.Date).Value = request.Fecha.ToDateTime(TimeOnly.MinValue);
            command.Parameters.Add("@Accion", SqlDbType.VarChar, 12).Value = accion;
            command.Parameters.Add("@CorrelationId", SqlDbType.VarChar, 100).Value =
                correlation.Length is > 0 and <= 100 ? correlation : Guid.NewGuid().ToString("N");
            command.Parameters.Add("@Tipo", SqlDbType.VarChar, 20).Value = (object?)tipo ?? DBNull.Value;
            command.Parameters.Add("@Titulo", SqlDbType.NVarChar, 180).Value = (object?)titulo ?? DBNull.Value;
            command.Parameters.Add("@Descripcion", SqlDbType.NVarChar, -1).Value = (object?)descripcion ?? DBNull.Value;
            command.Parameters.Add("@InscripcionId", SqlDbType.BigInt).Value =
                (object?)request.InscripcionId ?? DBNull.Value;

            await using var reader = await command.ExecuteReaderAsync(ct);
            if (!await reader.ReadAsync(ct))
                return Problem("El procedimiento no devolvió la sesión.");

            return Ok(new
            {
                sesionClaseId = reader.GetInt64(0),
                estado = reader.GetString(1),
                detalleId = reader.IsDBNull(2) ? (long?)null : reader.GetInt64(2)
            });
        }
        catch (SqlException error) when (error.Number is >= 56211 and <= 56217)
        {
            return StatusCode(error.Number switch
            {
                56214 or 56215 => 403,
                56216 => 409,
                _ => 400
            }, new { message = error.Message });
        }
    }

    private async Task<JsonElement> LeerJson(
        string sql, Guid actor, DateOnly fecha, long? horarioCursoId, CancellationToken ct)
    {
        await using var connection = NuevaConexion();
        await connection.OpenAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.Parameters.Add("@Actor", SqlDbType.UniqueIdentifier).Value = actor;
        command.Parameters.Add("@Fecha", SqlDbType.Date).Value = fecha.ToDateTime(TimeOnly.MinValue);
        if (horarioCursoId.HasValue)
            command.Parameters.Add("@HorarioCursoId", SqlDbType.BigInt).Value = horarioCursoId.Value;

        await using var reader = await command.ExecuteReaderAsync(ct);
        var json = new StringBuilder();
        while (await reader.ReadAsync(ct))
            json.Append(reader.GetString(0));

        using var document = JsonDocument.Parse(json.Length == 0 ? "[]" : json.ToString());
        return document.RootElement.Clone();
    }

    private SqlConnection NuevaConexion() => new(db.Database.GetConnectionString()
        ?? throw new InvalidOperationException("No existe la conexión a SQL Server."));

    private bool TryGetActor(out Guid actor) =>
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? User.FindFirstValue("sub"), out actor);

    private static bool FechaValida(DateOnly fecha) =>
        fecha != default && fecha <= DateOnly.FromDateTime(DateTime.UtcNow.AddHours(-6));

    private IActionResult FechaInvalida() =>
        BadRequest(new { message = "Indique una fecha válida que no sea futura." });

    public sealed record SesionRequest(
        DateOnly Fecha, string? Accion, string? Tipo, string? Titulo,
        string? Descripcion, long? InscripcionId);
}
