using System.Data;
using System.Security.Claims;
using System.Text.RegularExpressions;
using CentroEducativo.Identity.Api.Domain.Constants;
using CentroEducativo.Identity.Api.Infrastructure.Files;
using CentroEducativo.Identity.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CentroEducativo.Identity.Api.Controllers;

[ApiController]
[Route("api/planificaciones/versiones")]
[Authorize(Roles = ApplicationRoles.Teacher + "," + ApplicationRoles.Director)]
public sealed class PlanificacionesPdfController(
    ApplicationDbContext db,
    IOptions<FileStorageOptions> storage,
    IWebHostEnvironment environment) : ControllerBase
{
    [HttpGet("{versionId:long}/pdf")]
    public async Task<IActionResult> Descargar(long versionId, CancellationToken ct)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? User.FindFirstValue("sub"), out var actor))
            return Unauthorized();

        string key;
        string name;

        await db.Database.OpenConnectionAsync(ct);
        try
        {
            var connection = (SqlConnection)db.Database.GetDbConnection();
            await using var command = connection.CreateCommand();
            command.CommandText = """
                SELECT d.StorageKey, d.OriginalFileName
                FROM dbo.PlanificacionVersion AS v
                JOIN dbo.DocumentosUsuario AS d ON d.Id = v.DocumentoUsuarioId
                WHERE v.PlanificacionVersionId = @VersionId
                  AND d.IsActive = 1 AND d.ContentType = 'application/pdf'
                  AND EXISTS (
                      SELECT 1
                      FROM dbo.Usuarios AS u
                      JOIN dbo.UsuarioRoles AS ur ON ur.UserId = u.Id
                      JOIN dbo.Roles AS r ON r.Id = ur.RoleId
                      WHERE u.Id = @Actor AND u.Activo = 1
                        AND ((@Maestro = 1 AND r.Name = N'Maestro' AND d.UserId = u.Id)
                          OR (@Director = 1 AND r.Name = N'Director'
                              AND v.EnviadoEnUtc IS NOT NULL))
                  );
                """;
            command.Parameters.Add("@VersionId", SqlDbType.BigInt).Value = versionId;
            command.Parameters.Add("@Actor", SqlDbType.UniqueIdentifier).Value = actor;
            command.Parameters.Add("@Maestro", SqlDbType.Bit).Value =
                User.IsInRole(ApplicationRoles.Teacher);
            command.Parameters.Add("@Director", SqlDbType.Bit).Value =
                User.IsInRole(ApplicationRoles.Director);

            await using var reader = await command.ExecuteReaderAsync(ct);
            if (!await reader.ReadAsync(ct))
                return NotFound(new { message = "El PDF no está disponible para esta cuenta." });

            key = reader.GetString(0);
            name = reader.GetString(1);
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }

        // LocalFileStorageService genera claves yyyy/MM/<guid>.pdf.
        if (!Regex.IsMatch(key, @"\A[0-9]{4}/(?:0[1-9]|1[0-2])/[0-9a-f]{32}\.pdf\z",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            return NotFound(new { message = "La clave del PDF no es válida." });

        var root = Path.GetFullPath(storage.Value.RootPath, environment.ContentRootPath);
        var path = Path.Combine(root, key.Replace('/', Path.DirectorySeparatorChar));
        try
        {
            var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
                bufferSize: 81920, useAsync: true);
            return File(stream, "application/pdf", name);
        }
        catch (FileNotFoundException)
        {
            return NotFound(new { message = "El PDF no está en el almacenamiento de esta API." });
        }
        catch (DirectoryNotFoundException)
        {
            return NotFound(new { message = "El PDF no está en el almacenamiento de esta API." });
        }
    }
}
