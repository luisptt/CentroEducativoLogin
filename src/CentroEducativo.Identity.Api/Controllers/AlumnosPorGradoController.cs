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
[Route("api/alumnos-por-grado")]
[Authorize(Roles = ApplicationRoles.Secretary + "," + ApplicationRoles.Director + "," + ApplicationRoles.Administrator)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AlumnosPorGradoController(ApplicationDbContext db) : ControllerBase
{
    [HttpGet("grupos")]
    public Task<IActionResult> Grupos(CancellationToken ct) => Consultar("""
        SELECT g.GradoSeccionCicloId AS grupoId, c.Anio AS anio,
               gr.Nombre AS grado, s.Nombre AS seccion, c.Activo AS cicloActivo
        FROM dbo.GradoSeccionCiclo AS g
        JOIN dbo.CicloEscolar AS c ON c.CicloEscolarId = g.CicloEscolarId
        JOIN dbo.Grado AS gr ON gr.GradoId = g.GradoId
        JOIN dbo.Seccion AS s ON s.SeccionId = g.SeccionId
        ORDER BY c.Anio DESC, gr.Nombre, s.Nombre, g.GradoSeccionCicloId
        FOR JSON PATH;
        """, null, false, ct);

    [HttpGet("grupos/{grupoId:long}/alumnos")]
    public Task<IActionResult> Alumnos(long grupoId, CancellationToken ct) => Consultar("""
        SELECT e.EstudianteId AS estudianteId, p.Nombres AS nombres,
               p.Apellidos AS apellidos, i.Estado AS estado
        FROM dbo.GradoSeccionCiclo AS g
        JOIN dbo.InscripcionEstudiante AS i ON i.CicloEscolarId = g.CicloEscolarId
            AND i.GradoId = g.GradoId AND i.SeccionId = g.SeccionId
        JOIN dbo.Estudiante AS e ON e.EstudianteId = i.EstudianteId
        JOIN dbo.Persona AS p ON p.PersonaId = e.PersonaId
        WHERE g.GradoSeccionCicloId = @Id
        ORDER BY p.Apellidos, p.Nombres, e.EstudianteId
        FOR JSON PATH;
        """, grupoId, false, ct);

    [HttpGet("alumnos/{estudianteId:long}")]
    public Task<IActionResult> Ficha(long estudianteId, CancellationToken ct) => Consultar("""
            SELECT COALESCE((
            SELECT e.EstudianteId AS estudianteId, p.Nombres AS nombres,
                   p.Apellidos AS apellidos, e.Activo AS activo, p.CUI AS cui, p.FechaNacimiento AS fechaNacimiento, e.CodigoMineduc AS codigoMineduc,
                   JSON_QUERY((
                       SELECT i.InscripcionEstudianteId AS inscripcionEstudianteId,
                              g.GradoSeccionCicloId AS grupoId, c.Anio AS anio,
                              gr.Nombre AS grado, s.Nombre AS seccion,
                              i.FechaInscripcion AS fechaInscripcion, i.Estado AS estado
                       FROM dbo.InscripcionEstudiante AS i
                       JOIN dbo.GradoSeccionCiclo AS g ON g.CicloEscolarId = i.CicloEscolarId
                           AND g.GradoId = i.GradoId AND g.SeccionId = i.SeccionId
                       JOIN dbo.CicloEscolar AS c ON c.CicloEscolarId = i.CicloEscolarId
                       JOIN dbo.Grado AS gr ON gr.GradoId = i.GradoId
                       JOIN dbo.Seccion AS s ON s.SeccionId = i.SeccionId
                       WHERE i.EstudianteId = e.EstudianteId
                       ORDER BY c.Anio DESC, i.InscripcionEstudianteId DESC
                       FOR JSON PATH
                   )) AS matriculas,
                   JSON_QUERY((
                       SELECT ee.EstudianteEncargadoId AS estudianteEncargadoId,
                              CONCAT(pe.Nombres, N' ', pe.Apellidos) AS encargado,
                              tp.Nombre AS parentesco, ee.EsPrincipal AS esPrincipal, en.TelefonoContacto AS telefono, en.Direccion AS direccion,
                              ee.VigenteDesde AS vigenteDesde, ee.VigenteHasta AS vigenteHasta
                       FROM dbo.EstudianteEncargado AS ee
                       JOIN dbo.Encargado AS en ON en.EncargadoId = ee.EncargadoId
                       JOIN dbo.Persona AS pe ON pe.PersonaId = en.PersonaId
                       JOIN dbo.TipoParentesco AS tp ON tp.TipoParentescoId = ee.TipoParentescoId
                       WHERE ee.EstudianteId = e.EstudianteId
                       ORDER BY ee.VigenteDesde DESC, ee.EstudianteEncargadoId DESC
                       FOR JSON PATH, INCLUDE_NULL_VALUES
                   )) AS encargados
            FROM dbo.Estudiante AS e
            JOIN dbo.Persona AS p ON p.PersonaId = e.PersonaId
            WHERE e.EstudianteId = @Id
            FOR JSON PATH
            ), N'[]');
        """, estudianteId, true, ct);

    private async Task<IActionResult> Consultar(
        string consulta, long? id, bool ficha, CancellationToken ct)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? User.FindFirstValue("sub"), out var actor))
            return Unauthorized();

        if (id is <= 0)
            return BadRequest(new { message = "Indique un identificador válido." });

        await using var connection = new SqlConnection(db.Database.GetConnectionString()
            ?? throw new InvalidOperationException("No existe la conexión a SQL Server."));
        await connection.OpenAsync(ct);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            SET NOCOUNT ON;
            IF NOT EXISTS (
                SELECT 1
                FROM dbo.Usuarios AS u
                JOIN dbo.UsuarioRoles AS ur ON ur.UserId = u.Id
                JOIN dbo.Roles AS r ON r.Id = ur.RoleId
                WHERE u.Id = @Actor AND u.Activo = 1
                  AND r.Name IN (N'Secretaria', N'Director', N'Administrador')
            ) BEGIN SELECT CONVERT(bit, 0); RETURN; END;
            SELECT CONVERT(bit, 1);
            """ + Environment.NewLine + consulta;
        cmd.Parameters.Add("@Actor", SqlDbType.UniqueIdentifier).Value = actor;
        if (id.HasValue) cmd.Parameters.Add("@Id", SqlDbType.BigInt).Value = id.Value;

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct) || !reader.GetBoolean(0)) return Forbid();

        var json = new StringBuilder();
        if (await reader.NextResultAsync(ct))
        {
            while (await reader.ReadAsync(ct))
                if (!reader.IsDBNull(0)) json.Append(reader.GetString(0));
        }

        using var documento = JsonDocument.Parse(json.Length == 0 ? "[]" : json.ToString());
        var filas = documento.RootElement;
        if (!ficha) return Ok(filas.Clone());

        return filas.GetArrayLength() == 0
            ? NotFound(new { message = "No se encontró el estudiante." })
            : Ok(filas[0].Clone());
    }
}