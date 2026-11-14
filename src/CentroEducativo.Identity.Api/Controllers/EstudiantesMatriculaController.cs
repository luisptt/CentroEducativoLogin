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
[Route("api/estudiantes")]
[Authorize(Roles = ApplicationRoles.Secretary)]
public sealed class EstudiantesMatriculaController(ApplicationDbContext db) : ControllerBase
{
    private const string SecretariaActiva = """
        EXISTS (
            SELECT 1
            FROM dbo.Usuarios AS u
            JOIN dbo.UsuarioRoles AS ur ON ur.UserId = u.Id
            JOIN dbo.Roles AS r ON r.Id = ur.RoleId
            WHERE u.Id = @ActorUsuarioId AND u.Activo = 1 AND r.Name = N'Secretaria'
        )
        """;

    [HttpGet("catalogos")]
    public async Task<IActionResult> Catalogos(CancellationToken ct)
    {
        if (!TryActor(out var actor)) return Unauthorized();

        const string sql = """
            SELECT JSON_QUERY((
                SELECT g.GradoSeccionCicloId AS grupoId, c.Anio AS anio,
                       c.Activo AS cicloActivo, gr.Nombre AS grado, s.Nombre AS seccion,
                       c.FechaInicio AS fechaInicio, c.FechaFin AS fechaFin,
                       g.Cupo AS cupo
                FROM dbo.GradoSeccionCiclo AS g
                JOIN dbo.CicloEscolar AS c ON c.CicloEscolarId = g.CicloEscolarId
                JOIN dbo.Grado AS gr ON gr.GradoId = g.GradoId
                JOIN dbo.Seccion AS s ON s.SeccionId = g.SeccionId
                WHERE g.Activo = 1
                ORDER BY c.Anio DESC, gr.Nombre, s.Nombre, g.GradoSeccionCicloId
                FOR JSON PATH, INCLUDE_NULL_VALUES
            )) AS grupos,
            JSON_QUERY((
                SELECT TipoParentescoId AS tipoParentescoId, Nombre AS nombre
                FROM dbo.TipoParentesco
                WHERE Activo = 1
                ORDER BY Nombre, TipoParentescoId
                FOR JSON PATH
            )) AS parentescos
            FOR JSON PATH, WITHOUT_ARRAY_WRAPPER;
            """;

        var datos = await LeerAutorizado(sql, actor, null, ct);
        return datos is { } catalogos ? Ok(catalogos) : Forbid();
    }

    [HttpGet("encargados/por-cui")]
    public async Task<IActionResult> EncargadoPorCui(string? cui, CancellationToken ct)
    {
        if (!TryActor(out var actor)) return Unauthorized();

        cui = cui?.Trim();
        if (cui is null || !System.Text.RegularExpressions.Regex.IsMatch(cui, @"\A[0-9]{13}\z"))
            return BadRequest(new { message = "Indique un CUI de 13 dígitos." });

        const string sql = """
            SELECT COALESCE((
                SELECT en.EncargadoId AS encargadoId,
                       p.Nombres AS nombres, p.Apellidos AS apellidos,
                       en.TelefonoContacto AS telefono, en.Direccion AS direccion,
                       CONVERT(bit, CASE WHEN en.Activo = 1 AND p.Activo = 1 THEN 1 ELSE 0 END) AS activo
                FROM dbo.Encargado AS en
                JOIN dbo.Persona AS p ON p.PersonaId = en.PersonaId
                WHERE p.CUI = @Cui
                FOR JSON PATH, INCLUDE_NULL_VALUES
            ), N'[]');
            """;

        var datos = await LeerAutorizado(sql, actor, cui, ct);
        if (datos is not { } filas) return Forbid();

        var resultado = System.Text.Json.JsonSerializer.SerializeToElement(filas);
        return resultado.GetArrayLength() == 0
            ? NotFound(new { message = "No se encontró un encargado con ese CUI." })
            : Ok(resultado[0]);
    }

    [HttpGet("por-cui")]
    public async Task<IActionResult> PorCui(string? cui, CancellationToken ct)
    {
        if (!TryActor(out var actor)) return Unauthorized();

        cui = cui?.Trim();
        if (!CuiValido(cui))
            return BadRequest(new { message = "Indique un CUI de 13 dígitos." });

        const string sql = """
            SELECT COALESCE((
            SELECT e.EstudianteId AS estudianteId, p.Nombres AS nombres,
                   p.Apellidos AS apellidos, e.Activo AS activo,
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
                              tp.Nombre AS parentesco, ee.EsPrincipal AS esPrincipal,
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
            WHERE p.CUI = @Cui
            FOR JSON PATH
            ), N'[]');
            """;

        var datos = await LeerAutorizado(sql, actor, cui, ct);
        if (datos is not { } filas) return Forbid();

        return filas.GetArrayLength() == 0
            ? NotFound(new { message = "No se encontró un estudiante con ese CUI." })
            : Ok(filas[0]);
    }

    [HttpPost("matricular")]
    public Task<IActionResult> Matricular(MatriculaRequest input, CancellationToken ct)
    {
        if (!TryActor(out var actor))
            return Task.FromResult<IActionResult>(Unauthorized());

        if (input.GrupoId <= 0 || input.FechaInscripcion == default
            || !DatosPersonaValidos(input.Cui, input.Nombres, input.Apellidos)
            || input.CodigoMineduc?.Trim().Length > 30)
            return Task.FromResult<IActionResult>(
                BadRequest(new { message = "Revise el grupo, la fecha y los datos del estudiante." }));

        return Ejecutar("dbo.SP_RegistrarYMatricularEstudiante", actor, cmd =>
        {
            AgregarPersona(cmd, input.Cui!, input.Nombres!, input.Apellidos!);
            Agregar(cmd, "@GrupoId", SqlDbType.BigInt, input.GrupoId);
            Agregar(cmd, "@FechaInscripcion", SqlDbType.Date,
                input.FechaInscripcion.ToDateTime(TimeOnly.MinValue));
            Agregar(cmd, "@FechaNacimiento", SqlDbType.Date,
                input.FechaNacimiento?.ToDateTime(TimeOnly.MinValue));
            Agregar(cmd, "@CodigoMineduc", SqlDbType.VarChar, input.CodigoMineduc?.Trim(), 60);
        }, row => new
        {
            estudianteId = row.GetInt64(0),
            inscripcionEstudianteId = row.GetInt64(1),
            grupoId = row.GetInt64(2),
            estudianteNuevo = row.GetBoolean(3)
        }, ct);
    }

    [HttpPost("{estudianteId:long}/encargados")]
    public Task<IActionResult> Vincular(long estudianteId, EncargadoRequest input, CancellationToken ct)
    {
        if (!TryActor(out var actor))
            return Task.FromResult<IActionResult>(Unauthorized());

        var telefono = input.Telefono?.Trim();
        if (estudianteId <= 0 || input.TipoParentescoId <= 0
            || input.VigenteDesde == default || input.EsPrincipal is null
            || !DatosPersonaValidos(input.Cui, input.Nombres, input.Apellidos)
            || telefono is null || telefono.Length is < 8 or > 20
            || input.Direccion?.Trim().Length > 250)
            return Task.FromResult<IActionResult>(
                BadRequest(new { message = "Revise el parentesco, la vigencia y los datos del encargado." }));

        return Ejecutar("dbo.SP_RegistrarYVincularEncargado", actor, cmd =>
        {
            AgregarPersona(cmd, input.Cui!, input.Nombres!, input.Apellidos!);
            Agregar(cmd, "@EstudianteId", SqlDbType.BigInt, estudianteId);
            Agregar(cmd, "@TipoParentescoId", SqlDbType.SmallInt, input.TipoParentescoId);
            Agregar(cmd, "@EsPrincipal", SqlDbType.Bit, input.EsPrincipal.Value);
            Agregar(cmd, "@VigenteDesde", SqlDbType.Date,
                input.VigenteDesde.ToDateTime(TimeOnly.MinValue));
            Agregar(cmd, "@Telefono", SqlDbType.VarChar, telefono, 40);
            Agregar(cmd, "@Direccion", SqlDbType.NVarChar, input.Direccion?.Trim(), 500);
        }, row => new
        {
            estudianteEncargadoId = row.GetInt64(0),
            estudianteId = row.GetInt64(1),
            encargadoId = row.GetInt64(2),
            encargadoNuevo = row.GetBoolean(3),
            vinculoPrincipalCerradoId = row.IsDBNull(4) ? (long?)null : row.GetInt64(4)
        }, ct);
    }

    private async Task<JsonElement?> LeerAutorizado(
        string sql, Guid actor, string? cui, CancellationToken ct)
    {
        await using var connection = NuevaConexion();
        await connection.OpenAsync(ct);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = "SET NOCOUNT ON; IF NOT " + SecretariaActiva
            + " BEGIN RETURN; END;" + Environment.NewLine + sql;
        Agregar(cmd, "@ActorUsuarioId", SqlDbType.UniqueIdentifier, actor);
        if (cui is not null) Agregar(cmd, "@Cui", SqlDbType.Char, cui, 13);

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct)) return null;

        var json = new StringBuilder();
        do
        {
            if (!reader.IsDBNull(0)) json.Append(reader.GetString(0));
        }
        while (await reader.ReadAsync(ct));

        using var documento = JsonDocument.Parse(json.Length == 0 ? "[]" : json.ToString());
        return documento.RootElement.Clone();
    }

    private async Task<IActionResult> Ejecutar(
        string procedimiento, Guid actor, Action<SqlCommand> parametros,
        Func<SqlDataReader, object> resultado, CancellationToken ct)
    {
        await using var connection = NuevaConexion();
        await connection.OpenAsync(ct);
        await using var cmd = connection.CreateCommand();
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.CommandText = procedimiento;
        Agregar(cmd, "@ActorUsuarioId", SqlDbType.UniqueIdentifier, actor);

        var correlacion = HttpContext.TraceIdentifier;
        Agregar(cmd, "@CorrelationId", SqlDbType.VarChar,
            correlacion.Length is > 0 and <= 100 ? correlacion : Guid.NewGuid().ToString("N"), 100);
        parametros(cmd);

        try
        {
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            return await reader.ReadAsync(ct)
                ? Ok(resultado(reader))
                : Problem("El procedimiento no devolvió el resultado.");
        }
        catch (SqlException ex) when (ex.Number is >= 56401 and <= 56409 or >= 56430 and <= 56435)
        {
            return StatusCode(ex.Number switch
            {
                56402 or 56431 => 403,
                56404 or 56405 or 56406 or 56407 or 56408 or 56409
                    or 56433 or 56434 or 56435 => 409,
                _ => 400
            }, new { message = ex.Message, codigo = ex.Number });
        }
        catch (SqlException ex) when (ex.Number is 2601 or 2627)
        {
            return Conflict(new { message = "Ya existe un registro con esos datos." });
        }
    }

    private bool TryActor(out Guid actor) =>
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? User.FindFirstValue("sub"), out actor);

    private SqlConnection NuevaConexion() => new(db.Database.GetConnectionString()
        ?? throw new InvalidOperationException("No existe la conexión a SQL Server."));

    private static bool CuiValido(string? cui) =>
        cui is { Length: 13 } && cui.All(digito => digito is >= '0' and <= '9');

    private static bool DatosPersonaValidos(string? cui, string? nombres, string? apellidos) =>
        CuiValido(cui?.Trim())
        && nombres?.Trim().Length is > 0 and <= 200
        && apellidos?.Trim().Length is > 0 and <= 200;

    private static void AgregarPersona(SqlCommand cmd, string cui, string nombres, string apellidos)
    {
        Agregar(cmd, "@CUI", SqlDbType.VarChar, cui.Trim(), 30);
        Agregar(cmd, "@Nombres", SqlDbType.NVarChar, nombres.Trim(), 400);
        Agregar(cmd, "@Apellidos", SqlDbType.NVarChar, apellidos.Trim(), 400);
    }

    private static void Agregar(
        SqlCommand cmd, string nombre, SqlDbType tipo, object? valor, int longitud = 0)
    {
        var parametro = longitud > 0
            ? cmd.Parameters.Add(nombre, tipo, longitud)
            : cmd.Parameters.Add(nombre, tipo);
        parametro.Value = valor ?? DBNull.Value;
    }

    public sealed record MatriculaRequest(
        long GrupoId, DateOnly FechaInscripcion, string? Cui, string? Nombres,
        string? Apellidos, DateOnly? FechaNacimiento, string? CodigoMineduc);

    public sealed record EncargadoRequest(
        short TipoParentescoId, bool? EsPrincipal, DateOnly VigenteDesde,
        string? Cui, string? Nombres, string? Apellidos, string? Telefono, string? Direccion);
}
