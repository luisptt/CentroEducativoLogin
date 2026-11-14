using System.Data;
using System.Security.Claims;
using CentroEducativo.Identity.Api.Application.Abstractions.Files;
using CentroEducativo.Identity.Api.Application.Files;
using CentroEducativo.Identity.Api.Domain.Constants;
using CentroEducativo.Identity.Api.Domain.Entities;
using CentroEducativo.Identity.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace CentroEducativo.Identity.Api.Controllers;

[ApiController]
[Route("api/planificaciones")]
public sealed class PlanificacionesController(
    ApplicationDbContext db,
    IFileValidationService fileValidation,
    IFileStorageService fileStorage,
    ILogger<PlanificacionesController> logger) : ControllerBase
{
    [HttpPost("cargar")]
    [Authorize(Roles = ApplicationRoles.Teacher)]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(FileUploadConstraints.MaximumFileSizeBytes + 1024L * 1024L)]
    public async Task<IActionResult> Cargar(
        [FromForm] long asignacionId,
        [FromForm] short periodoId,
        [FromForm] IFormFile archivo,
        CancellationToken cancellationToken)
    {
        if (!TryGetActor(out var actor))
            return Unauthorized();

        if (asignacionId <= 0 || periodoId <= 0)
            return BadRequest(new { message = "Seleccione una asignación y un bimestre." });

        var validation = await fileValidation.ValidateAsync(archivo, cancellationToken);
        if (!validation.IsValid || validation.DetectedContentType != "application/pdf" ||
            validation.NormalizedExtension is not { } extension ||
            !string.Equals(extension.TrimStart('.'), "pdf", StringComparison.OrdinalIgnoreCase))
        {
            return BadRequest(new { message = validation.ErrorMessage ?? "Adjunte un PDF válido." });
        }

        var originalName = Path.GetFileName(archivo.FileName.Replace('\\', '/'));
        if (string.IsNullOrWhiteSpace(originalName) || originalName.Length > 255)
            return BadRequest(new { message = "El nombre del PDF debe tener entre 1 y 255 caracteres." });

        var documentId = Guid.NewGuid();
        var stored = await fileStorage.StoreAsync(archivo, extension, cancellationToken);
        var commitStarted = false;

        try
        {
            var strategy = db.Database.CreateExecutionStrategy();
            var result = await strategy.ExecuteInTransactionAsync(
                operation: async ct =>
                {
                    // Cada intento reconstruye las entidades de esta carga.
                    db.ChangeTracker.Clear();
                    db.UserDocuments.Add(new UserDocument
                    {
                        Id = documentId,
                        UserId = actor,
                        OriginalFileName = originalName,
                        StoredFileName = stored.StoredFileName,
                        StorageKey = stored.StorageKey,
                        ContentType = "application/pdf",
                        Extension = extension,
                        SizeBytes = stored.SizeBytes,
                        Sha256 = stored.Sha256,
                        IsActive = true
                    });

                    await db.SaveChangesAsync(ct);

                    var version = await ExecuteAsync(
                        actor, "CARGAR", ct,
                        asignacionId: asignacionId,
                        periodoId: periodoId,
                        documentoId: documentId);

                    // A partir de aquí EF puede intentar confirmar la transacción.
                    commitStarted = true;
                    return version;
                },
                verifySucceeded: ct => db.UserDocuments.AsNoTracking()
                    .AnyAsync(document => document.Id == documentId, ct),
                cancellationToken: cancellationToken);

            return Ok(result);
        }
        catch (SqlException error) when (!commitStarted && error.Number is >= 56111 and <= 56119)
        {
            return SqlResponse(error);
        }
        finally
        {
            // Si la conexión falla al confirmar, conserva el archivo hasta conocer
            // el resultado de la confirmación para evitar romper una referencia válida.
            if (!commitStarted)
            {
                try
                {
                    await fileStorage.DeleteIfExistsAsync(stored.StorageKey, CancellationToken.None);
                }
                catch (Exception error)
                {
                    logger.LogWarning(error, "No se pudo limpiar el PDF de carga {DocumentoId}.", documentId);
                }
            }
        }
    }

    [HttpPost("versiones/{versionId:long}/enviar")]
    [Authorize(Roles = ApplicationRoles.Teacher)]
    public Task<IActionResult> Enviar(long versionId, CancellationToken cancellationToken) =>
        CambiarEstado("ENVIAR", versionId, null, cancellationToken);

    [HttpPost("versiones/{versionId:long}/revisar")]
    [Authorize(Roles = ApplicationRoles.Director)]
    public Task<IActionResult> Revisar(
        long versionId, [FromBody] RevisionRequest request, CancellationToken cancellationToken) =>
        CambiarEstado("REVISAR", versionId, request, cancellationToken);

    private async Task<IActionResult> CambiarEstado(
        string accion, long versionId, RevisionRequest? request, CancellationToken cancellationToken)
    {
        if (!TryGetActor(out var actor))
            return Unauthorized();

        var resultado = request?.Resultado?.Trim().ToUpperInvariant();
        var observacion = request?.Observacion?.Trim();
        if (versionId <= 0 || observacion?.Length > 1000 ||
            (accion == "REVISAR" && resultado is not ("APROBADO" or "NO_APROBADO")))
        {
            return BadRequest(new { message = "Revise la versión, el resultado y la observación." });
        }

        try
        {
            await db.Database.OpenConnectionAsync(cancellationToken);
            return Ok(await ExecuteAsync(
                actor, accion, cancellationToken,
                versionId: versionId, resultado: resultado, observacion: observacion));
        }
        catch (SqlException error) when (error.Number is >= 56111 and <= 56119)
        {
            return SqlResponse(error);
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }

    private async Task<PlanificacionResult> ExecuteAsync(
        Guid actor, string accion, CancellationToken cancellationToken,
        long? asignacionId = null, short? periodoId = null, Guid? documentoId = null,
        long? versionId = null, string? resultado = null, string? observacion = null)
    {
        var connection = (SqlConnection)db.Database.GetDbConnection();
        await using var command = connection.CreateCommand();
        command.Transaction = (SqlTransaction?)db.Database.CurrentTransaction?.GetDbTransaction();
        command.CommandType = CommandType.StoredProcedure;
        command.CommandText = "dbo.SP_GestionarPlanificacion";
        command.Parameters.Add("@ActorUsuarioId", SqlDbType.UniqueIdentifier).Value = actor;
        command.Parameters.Add("@Accion", SqlDbType.VarChar, 12).Value = accion;
        var correlationId = HttpContext.TraceIdentifier;

        command.Parameters.Add("@CorrelationId", SqlDbType.VarChar, 100).Value =
            correlationId.Length is > 0 and <= 100 ? correlationId : Guid.NewGuid().ToString("N");
        command.Parameters.Add("@AsignacionId", SqlDbType.BigInt).Value = (object?)asignacionId ?? DBNull.Value;
        command.Parameters.Add("@PeriodoId", SqlDbType.SmallInt).Value = (object?)periodoId ?? DBNull.Value;
        command.Parameters.Add("@DocumentoId", SqlDbType.UniqueIdentifier).Value = (object?)documentoId ?? DBNull.Value;
        command.Parameters.Add("@VersionId", SqlDbType.BigInt).Value = (object?)versionId ?? DBNull.Value;
        command.Parameters.Add("@Resultado", SqlDbType.VarChar, 12).Value = (object?)resultado ?? DBNull.Value;
        command.Parameters.Add("@Observacion", SqlDbType.NVarChar, 1000).Value = (object?)observacion ?? DBNull.Value;

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
            throw new InvalidOperationException("El procedimiento no devolvió la versión de planificación.");

        return new PlanificacionResult(reader.GetInt64(0), reader.GetInt64(1), reader.GetInt32(2), reader.GetString(3));
    }

    private bool TryGetActor(out Guid actor) =>
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub"), out actor);

    private IActionResult SqlResponse(SqlException error) =>
        StatusCode(error.Number switch
        {
            56112 => 403,
            56117 => 404,
            56115 or 56116 or 56118 or 56119 => 409,
            _ => 400
        }, new { message = error.Message });

    public sealed record RevisionRequest(string? Resultado, string? Observacion);

    private sealed record PlanificacionResult(
        long PlanificacionId, long PlanificacionVersionId, int NumeroVersion, string Estado);
}
