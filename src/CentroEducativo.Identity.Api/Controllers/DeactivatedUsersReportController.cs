
using System.Data;
using CentroEducativo.Identity.Api.Domain.Constants;
using CentroEducativo.Identity.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace CentroEducativo.Identity.Api.Controllers;

[ApiController]
[Route("api/admin/reports/deactivated-users")]
[Authorize(Roles = ApplicationRoles.Administrator)]
public sealed class DeactivatedUsersReportController
    : ControllerBase
{
    private readonly ApplicationDbContext _db;

    public DeactivatedUsersReportController(
        ApplicationDbContext db)
    {
        _db = db;
    }

    [HttpGet]
    public async Task<IActionResult> GetReport(
        CancellationToken cancellationToken)
    {
        // Exigir MFA al Administrador.
        if (!User.HasClaim("amr", "mfa"))
        {
            return Forbid();
        }

        Response.Headers.CacheControl = "no-store, no-cache";

        var resultado = new List<UsuarioDesactivadoReporte>();

        // Reutilizar la configuración SQL del DbContext.
        var connectionString =
            _db.Database.GetConnectionString();

        await using var connection =
            new SqlConnection(connectionString);

        await connection.OpenAsync(cancellationToken);

        await using var command = new SqlCommand(
            "dbo.SP_ReporteUsuariosDesactivados",
            connection
        );

        command.CommandType = CommandType.StoredProcedure;

        await using var reader =
            await command.ExecuteReaderAsync(
                cancellationToken
            );

        while (await reader.ReadAsync(cancellationToken))
        {
            resultado.Add(
                new UsuarioDesactivadoReporte(
                    reader.GetGuid(0),
                    reader.IsDBNull(1)
                        ? string.Empty
                        : reader.GetString(1),
                    reader.IsDBNull(2)
                        ? null
                        : reader.GetString(2),
                    reader.IsDBNull(3)
                        ? null
                        : reader.GetString(3),
                    reader.GetFieldValue<DateTimeOffset>(4),
                    reader.IsDBNull(5)
                        ? null
                        : reader.GetString(5)
                )
            );
        }

        return Ok(resultado);
    }
}

public sealed record UsuarioDesactivadoReporte(
    Guid UsuarioId,
    string UsuarioDesactivado,
    string? DesactivadoPor,
    string? RolResponsable,
    DateTimeOffset FechaDesactivacionUtc,
    string? IdentificadorAuditoria
);
