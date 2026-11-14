using System.Data;
using System.Security.Claims;
using System.Text.RegularExpressions;
using CentroEducativo.Identity.Api.Application.Abstractions.Files;
using CentroEducativo.Identity.Api.Application.Files;
using CentroEducativo.Identity.Api.Domain.Constants;
using CentroEducativo.Identity.Api.Domain.Entities;
using CentroEducativo.Identity.Api.Infrastructure.Files;
using CentroEducativo.Identity.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Options;

namespace CentroEducativo.Identity.Api.Controllers;

[ApiController]
[Route("api/alumnos-por-grado/alumnos/{estudianteId:long}/expediente")]
[Authorize(Roles = ExpedientesEstudianteController.Lectores)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ExpedientesEstudianteController(
    ApplicationDbContext db,
    IFileValidationService fileValidation,
    IFileStorageService fileStorage,
    IOptions<FileStorageOptions> storage,
    IWebHostEnvironment environment,
    ILogger<ExpedientesEstudianteController> logger) : ControllerBase
{
    private const string Editores = ApplicationRoles.Secretary + "," + ApplicationRoles.Director;
    internal const string Lectores = Editores + "," + ApplicationRoles.Administrator;

    private const string PermisoSql = """
        SELECT CONVERT(bit, CASE WHEN EXISTS (
            SELECT 1
            FROM dbo.Usuarios AS u
            JOIN dbo.UsuarioRoles AS ur ON ur.UserId = u.Id
            JOIN dbo.Roles AS r ON r.Id = ur.RoleId
            WHERE u.Id = @Actor AND u.Activo = 1
              AND ((@Secretaria = 1 AND r.Name = N'Secretaria')
                OR (@Director = 1 AND r.Name = N'Director')
                OR (@Administrador = 1 AND r.Name = N'Administrador'))
        ) THEN 1 ELSE 0 END);
        """;

    [HttpGet]
    public async Task<IActionResult> Historial(long estudianteId, CancellationToken ct)
    {
        if (!TryActor(out var actor)) return Unauthorized();

        await using var connection = NuevaConexion();
        await connection.OpenAsync(ct);
        if (!await TienePermiso(connection, null, actor, editar: false, ct))
            return Forbid();

        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            SELECT v.NumeroVersion, d.OriginalFileName, v.MotivoCambio, v.CargadoEnUtc
            FROM dbo.ExpedienteEstudianteVersion AS v
            JOIN dbo.DocumentosUsuario AS d ON d.Id = v.DocumentoUsuarioId
            WHERE v.EstudianteId = @Estudiante AND d.IsActive = 1
              AND d.ContentType = 'application/pdf'
            ORDER BY v.NumeroVersion DESC;
            """;
        cmd.Parameters.Add("@Estudiante", SqlDbType.BigInt).Value = estudianteId;

        var versiones = new List<VersionPdf>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            versiones.Add(new VersionPdf(
                reader.GetInt32(0),
                reader.GetString(1),
                reader.IsDBNull(2) ? null : reader.GetString(2),
                DateTime.SpecifyKind(reader.GetDateTime(3), DateTimeKind.Utc)));
        }

        return Ok(versiones);
    }

    [HttpGet("versiones/{numero:int}/pdf")]
    public async Task<IActionResult> Descargar(long estudianteId, int numero, CancellationToken ct)
    {
        if (!TryActor(out var actor)) return Unauthorized();

        string clave;
        string nombre;

        await using (var connection = NuevaConexion())
        {
            await connection.OpenAsync(ct);
            if (!await TienePermiso(connection, null, actor, editar: false, ct))
                return Forbid();

            await using var cmd = connection.CreateCommand();
            cmd.CommandText = """
                SELECT d.StorageKey, d.OriginalFileName
                FROM dbo.ExpedienteEstudianteVersion AS v
                JOIN dbo.DocumentosUsuario AS d ON d.Id = v.DocumentoUsuarioId
                WHERE v.EstudianteId = @Estudiante AND v.NumeroVersion = @Numero
                  AND d.IsActive = 1 AND d.ContentType = 'application/pdf';
                """;
            cmd.Parameters.Add("@Estudiante", SqlDbType.BigInt).Value = estudianteId;
            cmd.Parameters.Add("@Numero", SqlDbType.Int).Value = numero;

            await using var reader = await cmd.ExecuteReaderAsync(ct);
            if (!await reader.ReadAsync(ct)) return NotFound();
            clave = reader.GetString(0);
            nombre = reader.GetString(1);
        }

        if (!Regex.IsMatch(clave, @"\A[0-9]{4}/(?:0[1-9]|1[0-2])/[0-9a-f]{32}\.pdf\z",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            return NotFound();

        var raiz = Path.GetFullPath(storage.Value.RootPath, environment.ContentRootPath);
        var ruta = Path.Combine(raiz, clave.Replace('/', Path.DirectorySeparatorChar));

        try
        {
            var stream = new FileStream(ruta, FileMode.Open, FileAccess.Read, FileShare.Read,
                bufferSize: 81920, useAsync: true);
            return File(stream, "application/pdf", nombre);
        }
        catch (IOException error) when (error is FileNotFoundException or DirectoryNotFoundException)
        {
            return NotFound(new { message = "El PDF no está en el almacenamiento de esta API." });
        }
    }

    [HttpPost]
    [Authorize(Roles = Editores)]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(FileUploadConstraints.MaximumFileSizeBytes + 1024L * 1024L)]
    public async Task<IActionResult> Cargar(
        long estudianteId, [FromForm] IFormFile archivo, [FromForm] int? versionEsperada,
        [FromForm] string? motivo, CancellationToken ct)
    {
        if (!TryActor(out var actor)) return Unauthorized();

        motivo = motivo?.Trim();
        if (estudianteId <= 0 || versionEsperada is null or < 0 or int.MaxValue
            || motivo?.Length > 500
            || (versionEsperada > 0 && string.IsNullOrWhiteSpace(motivo)))
        {
            return BadRequest(new { message = "Indique la versión consultada y el motivo del reemplazo." });
        }

        await using (var connection = NuevaConexion())
        {
            await connection.OpenAsync(ct);
            if (!await TienePermiso(connection, null, actor, editar: true, ct))
                return Forbid();
        }

        var validacion = await fileValidation.ValidateAsync(archivo, ct);
        if (!validacion.IsValid || validacion.DetectedContentType != "application/pdf"
            || validacion.NormalizedExtension is not { } extension
            || !string.Equals(extension.TrimStart('.'), "pdf", StringComparison.OrdinalIgnoreCase))
        {
            return BadRequest(new { message = validacion.ErrorMessage ?? "Adjunte un PDF válido." });
        }

        var nombre = Path.GetFileName(archivo.FileName.Replace('\\', '/'));
        if (string.IsNullOrWhiteSpace(nombre) || nombre.Length > 255)
            return BadRequest(new { message = "Use un nombre de archivo de hasta 255 caracteres." });

        var documentoId = Guid.NewGuid();
        var almacenado = await fileStorage.StoreAsync(archivo, extension, ct);
        var commitIniciado = false;
        var numero = versionEsperada.Value + 1;

        try
        {
            var estrategia = db.Database.CreateExecutionStrategy();
            var resultado = await estrategia.ExecuteInTransactionAsync(
                operation: async token =>
                {
                    db.ChangeTracker.Clear();
                    var connection = (SqlConnection)db.Database.GetDbConnection();
                    var transaccion = (SqlTransaction)db.Database.CurrentTransaction!.GetDbTransaction();

                    if (!await TienePermiso(connection, transaccion, actor, editar: true, token))
                        return 403;

                    await using var cmd = connection.CreateCommand();
                    cmd.Transaction = transaccion;
                    cmd.CommandText = """
                        IF NOT EXISTS (
                            SELECT 1 FROM dbo.Estudiante WITH (UPDLOCK, HOLDLOCK)
                            WHERE EstudianteId = @Estudiante
                        )
                        BEGIN
                            SELECT -1;
                            RETURN;
                        END;

                        SELECT ISNULL(MAX(NumeroVersion), 0)
                        FROM dbo.ExpedienteEstudianteVersion
                        WHERE EstudianteId = @Estudiante;
                        """;
                    cmd.Parameters.Add("@Estudiante", SqlDbType.BigInt).Value = estudianteId;

                    var actual = (int)(await cmd.ExecuteScalarAsync(token))!;
                    if (actual < 0) return 404;
                    if (actual != versionEsperada.Value) return 409;

                    db.UserDocuments.Add(new UserDocument
                    {
                        Id = documentoId,
                        UserId = actor,
                        OriginalFileName = nombre,
                        StoredFileName = almacenado.StoredFileName,
                        StorageKey = almacenado.StorageKey,
                        ContentType = "application/pdf",
                        Extension = extension,
                        SizeBytes = almacenado.SizeBytes,
                        Sha256 = almacenado.Sha256,
                        IsActive = true
                    });
                    await db.SaveChangesAsync(token);

                    cmd.CommandText = """
                        INSERT dbo.ExpedienteEstudianteVersion
                            (EstudianteId, NumeroVersion, DocumentoUsuarioId, MotivoCambio)
                        VALUES (@Estudiante, @Numero, @Documento, @Motivo);
                        """;
                    cmd.Parameters.Add("@Numero", SqlDbType.Int).Value = numero;
                    cmd.Parameters.Add("@Documento", SqlDbType.UniqueIdentifier).Value = documentoId;
                    cmd.Parameters.Add("@Motivo", SqlDbType.NVarChar, 500).Value =
                        string.IsNullOrEmpty(motivo) ? DBNull.Value : motivo;
                    await cmd.ExecuteNonQueryAsync(token);

                    commitIniciado = true;
                    return 200;
                },
                verifySucceeded: token => db.UserDocuments.AsNoTracking()
                    .AnyAsync(d => d.Id == documentoId, token),
                cancellationToken: ct);

            return resultado switch
            {
                200 => Ok(new { numeroVersion = numero, nombreArchivo = nombre }),
                403 => Forbid(),
                404 => NotFound(new { message = "No se encontró el estudiante." }),
                _ => Conflict(new
                {
                    message = "El expediente cambió. Consulta la versión actual antes de volver a cargar."
                })
            };
        }
        finally
        {
            if (!commitIniciado)
            {
                try
                {
                    await fileStorage.DeleteIfExistsAsync(almacenado.StorageKey, CancellationToken.None);
                }
                catch (Exception error)
                {
                    logger.LogWarning(error, "No se pudo limpiar el PDF del expediente {DocumentoId}.", documentoId);
                }
            }
        }
    }

    private bool TryActor(out Guid actor) =>
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? User.FindFirstValue("sub"), out actor);

    private SqlConnection NuevaConexion() => new(db.Database.GetConnectionString()
        ?? throw new InvalidOperationException("No existe la conexión a SQL Server."));

    private async Task<bool> TienePermiso(
        SqlConnection connection, SqlTransaction? transaccion, Guid actor, bool editar, CancellationToken ct)
    {
        await using var cmd = connection.CreateCommand();
        cmd.Transaction = transaccion;
        cmd.CommandText = PermisoSql;
        cmd.Parameters.Add("@Actor", SqlDbType.UniqueIdentifier).Value = actor;
        cmd.Parameters.Add("@Secretaria", SqlDbType.Bit).Value = User.IsInRole(ApplicationRoles.Secretary);
        cmd.Parameters.Add("@Director", SqlDbType.Bit).Value = User.IsInRole(ApplicationRoles.Director);
        cmd.Parameters.Add("@Administrador", SqlDbType.Bit).Value =
            !editar && User.IsInRole(ApplicationRoles.Administrator);

        return await cmd.ExecuteScalarAsync(ct) is true;
    }

    public sealed record VersionPdf(
        int NumeroVersion, string NombreArchivo, string? MotivoCambio, DateTime CargadoEnUtc);
}