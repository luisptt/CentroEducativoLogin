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
[Route("api/consultas-academicas")]
[Authorize(Roles = ApplicationRoles.Director)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ConsultasAcademicasController(ApplicationDbContext db) : ControllerBase
{
    [HttpGet("sesiones")]
    public async Task<IActionResult> Sesiones(DateOnly fecha, CancellationToken ct)
    {
        if (fecha == default || fecha > DateOnly.FromDateTime(DateTime.UtcNow.AddHours(-6)))
            return BadRequest(new { message = "Seleccione una fecha válida y no futura." });

        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? User.FindFirstValue("sub"), out var actor))
            return Unauthorized();

        await using var connection = new SqlConnection(db.Database.GetConnectionString());
        await connection.OpenAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SET NOCOUNT ON;
            IF NOT EXISTS (
                SELECT 1
                FROM dbo.Usuarios AS u
                JOIN dbo.UsuarioRoles AS ur ON ur.UserId = u.Id
                JOIN dbo.Roles AS r ON r.Id = ur.RoleId
                WHERE u.Id = @Actor AND u.Activo = 1 AND r.Name = N'Director'
            )
            BEGIN
                SELECT CAST(0 AS bit);
                RETURN;
            END;
            SELECT CAST(1 AS bit);

            SELECT s.SesionClaseId AS sesionClaseId, s.DocenteId AS docenteId,
                   u.UserName AS maestro, oc.OfertaCursoId AS ofertaCursoId,
                   hc.HorarioCursoId AS horarioCursoId,
                   c.Nombre AS curso, gr.Nombre AS grado, sec.Nombre AS seccion,
                   s.Estado AS estado,
                   JSON_QUERY((
                       SELECT a.ActividadClaseId AS actividadId, a.Tipo AS tipo,
                              a.Titulo AS titulo, a.Descripcion AS descripcion
                       FROM dbo.ActividadClase AS a
                       WHERE a.SesionClaseId = s.SesionClaseId
                       ORDER BY a.ActividadClaseId
                       FOR JSON PATH
                   )) AS actividades,
                   JSON_QUERY((
                       SELECT i.IncidenciaAcademicaId AS incidenciaId,
                              CASE WHEN i.InscripcionEstudianteId IS NULL THEN N'Todo el grupo'
                                   WHEN p.PersonaId IS NULL THEN N'Estudiante sin nombre disponible'
                                   ELSE CONCAT(p.Nombres, N' ', p.Apellidos) END AS alcance,
                              i.Descripcion AS descripcion
                       FROM dbo.IncidenciaAcademica AS i
                       LEFT JOIN dbo.InscripcionEstudiante AS ie
                           ON ie.InscripcionEstudianteId = i.InscripcionEstudianteId
                       LEFT JOIN dbo.Estudiante AS e ON e.EstudianteId = ie.EstudianteId
                       LEFT JOIN dbo.Persona AS p ON p.PersonaId = e.PersonaId
                       WHERE i.SesionClaseId = s.SesionClaseId
                       ORDER BY i.IncidenciaAcademicaId
                       FOR JSON PATH
                   )) AS incidencias
            FROM dbo.SesionClase AS s
            JOIN dbo.PersonalInstitucional AS pi ON pi.PersonalId = s.DocenteId
            JOIN dbo.Usuarios AS u ON u.Id = pi.UsuarioId
            JOIN dbo.HorarioCurso AS hc ON hc.HorarioCursoId = s.HorarioCursoId
            JOIN dbo.OfertaCurso AS oc ON oc.OfertaCursoId = hc.OfertaCursoId
            JOIN dbo.Curso AS c ON c.CursoId = oc.CursoId
            JOIN dbo.GradoSeccionCiclo AS g ON g.GradoSeccionCicloId = oc.GradoSeccionCicloId
            JOIN dbo.Grado AS gr ON gr.GradoId = g.GradoId
            JOIN dbo.Seccion AS sec ON sec.SeccionId = g.SeccionId
            WHERE s.Fecha = @Fecha
            ORDER BY u.UserName, gr.Nombre, sec.Nombre, c.Nombre, s.SesionClaseId
            FOR JSON PATH;
            """;
        command.Parameters.Add("@Actor", SqlDbType.UniqueIdentifier).Value = actor;
        command.Parameters.Add("@Fecha", SqlDbType.Date).Value = fecha.ToDateTime(TimeOnly.MinValue);

        await using var reader = await command.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct) || !reader.GetBoolean(0))
            return Forbid();

        if (!await reader.NextResultAsync(ct))
            return Problem("No se recibió el resultado de sesiones.");

        var json = new StringBuilder();
        while (await reader.ReadAsync(ct))
        {
            if (!reader.IsDBNull(0)) json.Append(reader.GetString(0));
        }

        using var document = JsonDocument.Parse(json.Length == 0 ? "[]" : json.ToString());
        return Ok(document.RootElement.Clone());
    }
}