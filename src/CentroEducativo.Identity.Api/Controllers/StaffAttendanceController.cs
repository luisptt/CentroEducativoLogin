using System.Data;
using System.Security.Claims;
using System.Text.Json;
using CentroEducativo.Identity.Api.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;

namespace CentroEducativo.Identity.Api.Controllers;

[ApiController]
[Route("api/attendance/staff")]
public sealed class StaffAttendanceController(IConfiguration configuration) : ControllerBase
{
    private const string Managers = ApplicationRoles.Administrator + "," +
        ApplicationRoles.Director + "," + ApplicationRoles.Secretary;

    [HttpGet]
    [Authorize(Roles = Managers)]
    public async Task<IActionResult> List(DateOnly fecha, CancellationToken cancellationToken)
    {
        if (fecha == default)
            return BadRequest(new { message = "Indique la fecha de asistencia." });

        await using var connection = await OpenConnection(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT pi.PersonalId, u.UserName,
                   CAST(CASE WHEN d.PersonalId IS NULL THEN 0 ELSE 1 END AS bit),
                   a.Estado, CONVERT(varchar(8), a.HoraEntrada, 108), a.Observacion,
                   a.ConfirmadoEnUtc, a.Version
            FROM dbo.PersonalInstitucional AS pi
            JOIN dbo.Usuarios AS u ON u.Id = pi.UsuarioId
            JOIN dbo.Cargo AS c ON c.CargoId = pi.CargoId
            LEFT JOIN dbo.Docente AS d ON d.PersonalId = pi.PersonalId
            LEFT JOIN dbo.AsistenciaPersonal AS a ON a.PersonalId = pi.PersonalId AND a.Fecha = @Fecha
            WHERE pi.FechaIngreso <= @Fecha AND (pi.FechaEgreso IS NULL OR pi.FechaEgreso >= @Fecha)
              AND (d.PersonalId IS NOT NULL OR (@Administrador = 1 AND c.Codigo <> 'DOCENTE'))
            ORDER BY u.UserName, pi.PersonalId;
            """;
        command.Parameters.Add("@Fecha", SqlDbType.Date).Value = fecha.ToDateTime(TimeOnly.MinValue);
        command.Parameters.Add("@Administrador", SqlDbType.Bit).Value = User.IsInRole(ApplicationRoles.Administrator);

        await using var rows = await command.ExecuteReaderAsync(cancellationToken);
        var result = new List<object>();
        while (await rows.ReadAsync(cancellationToken))
        {
            result.Add(new
            {
                personalId = rows.GetInt64(0),
                usuario = rows.GetString(1),
                docente = rows.GetBoolean(2),
                estado = rows.IsDBNull(3) ? null : rows.GetString(3),
                horaEntrada = rows.IsDBNull(4) ? null : rows.GetString(4),
                observacion = rows.IsDBNull(5) ? null : rows.GetString(5),
                autorizado = !rows.IsDBNull(6),
                version = rows.IsDBNull(7) ? null : Convert.ToBase64String(rows.GetFieldValue<byte[]>(7))
            });
        }
        return Ok(result);
    }

    [HttpPost("entry")]
    [Authorize(Roles = ApplicationRoles.Teacher)]
    public Task<IActionResult> Entry(CancellationToken cancellationToken) =>
        Write(ApplicationRoles.Teacher, "MARCAR_ENTRADA", null, cancellationToken);

    [HttpPost("register")]
    [Authorize(Roles = ApplicationRoles.Administrator)]
    public Task<IActionResult> Register(StaffChange input, CancellationToken cancellationToken) =>
        Write(ApplicationRoles.Administrator, "REGISTRAR", input, cancellationToken);

    [HttpPost("approve")]
    [Authorize(Roles = Managers)]
    public Task<IActionResult> Approve(StaffChange input, CancellationToken cancellationToken) =>
        Write(ManagerRole(), "AUTORIZAR", input, cancellationToken);

    [HttpPost("correct")]
    [Authorize(Roles = Managers)]
    public Task<IActionResult> Correct(StaffChange input, CancellationToken cancellationToken) =>
        Write(ManagerRole(), "CORREGIR", input, cancellationToken);

    private string ManagerRole() => User.IsInRole(ApplicationRoles.Administrator)
        ? ApplicationRoles.Administrator
        : User.IsInRole(ApplicationRoles.Secretary) ? ApplicationRoles.Secretary : ApplicationRoles.Director;

    private async Task<IActionResult> Write(
        string role, string action, StaffChange? input, CancellationToken cancellationToken)
    {
        var actorId = User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? User.FindFirstValue("sub");

        if (!Guid.TryParse(actorId, out var actor))
            return Unauthorized();

        if (input is not null && (input.PersonalId <= 0 || input.Fecha == default ||
            input.Estado?.Length > 24 || input.Observacion?.Length > 500 || input.Motivo?.Length > 500 ||
            ((action is "AUTORIZAR" or "CORREGIR") && input.Version?.Length != 8)))
            return BadRequest(new { message = "Revise la fecha, los campos y la versión del registro." });

        try
        {
            await using var connection = await OpenConnection(cancellationToken);
            await using var command = connection.CreateCommand();
            command.CommandType = CommandType.StoredProcedure;
            command.CommandText = "dbo.SP_GestionarAsistenciaPersonal";
            command.Parameters.Add("@ActorUsuarioId", SqlDbType.UniqueIdentifier).Value = actor;
            command.Parameters.Add("@ActorRol", SqlDbType.NVarChar, 100).Value = role;
            command.Parameters.Add("@Accion", SqlDbType.VarChar, 20).Value = action;
            var correlation = HttpContext.TraceIdentifier;
            command.Parameters.Add("@CorrelationId", SqlDbType.VarChar, 100).Value =
                correlation.Length <= 100 ? correlation : Guid.NewGuid().ToString("N");

            if (input is not null)
            {
                command.Parameters.Add("@PersonalId", SqlDbType.BigInt).Value = input.PersonalId;
                command.Parameters.Add("@Fecha", SqlDbType.Date).Value = input.Fecha.ToDateTime(TimeOnly.MinValue);
                command.Parameters.Add("@Estado", SqlDbType.VarChar, 24).Value = (object?)input.Estado ?? DBNull.Value;
                command.Parameters.Add("@HoraEntrada", SqlDbType.Time).Value =
                    (object?)input.HoraEntrada?.ToTimeSpan() ?? DBNull.Value;
                command.Parameters.Add("@Observacion", SqlDbType.NVarChar, 500).Value = (object?)input.Observacion ?? DBNull.Value;
                command.Parameters.Add("@Motivo", SqlDbType.NVarChar, 500).Value = (object?)input.Motivo ?? DBNull.Value;
                command.Parameters.Add("@Version", SqlDbType.Binary, 8).Value = (object?)input.Version ?? DBNull.Value;
            }

            await using var result = await command.ExecuteReaderAsync(cancellationToken);
            if (!await result.ReadAsync(cancellationToken))
                return Problem("El procedimiento no devolvió el registro.");
            using var document = JsonDocument.Parse(result.GetString(2));
            return Ok(new { version = result.GetFieldValue<byte[]>(1), registro = document.RootElement.Clone() });
        }
        catch (SqlException error) when (error.Number is >= 56001 and <= 56011)
        {
            var status = error.Number switch
            {
                56003 => 403,
                56005 or 56008 => 404,
                56007 or 56009 or 56010 => 409,
                _ => 400
            };
            return StatusCode(status, new { message = error.Message });
        }
    }

    private async Task<SqlConnection> OpenConnection(CancellationToken cancellationToken)
    {
        var connection = new SqlConnection(configuration.GetConnectionString("SqlServer"));
        try
        {
            await connection.OpenAsync(cancellationToken);
            return connection;
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    public sealed record StaffChange(
        long PersonalId, DateOnly Fecha, string? Estado, TimeOnly? HoraEntrada,
        string? Observacion, string? Motivo, byte[]? Version);
}
