using System.Data;
using CentroEducativo.Identity.Api.Application.Abstractions.Academic;
using CentroEducativo.Identity.Api.Application.Abstractions.Auditing;
using CentroEducativo.Identity.Api.Application.Academic;
using CentroEducativo.Identity.Api.Application.Auditing;
using CentroEducativo.Identity.Api.Domain.Constants;
using CentroEducativo.Identity.Api.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace CentroEducativo.Identity.Api.Infrastructure.Academic;

public sealed class SqlServerAcademicScheduleDraftManagementService
    : IAcademicScheduleDraftManagementService
{
    private readonly ApplicationDbContext _dbContext;
    private readonly IAuditOutboxService _auditOutboxService;

    public SqlServerAcademicScheduleDraftManagementService(
        ApplicationDbContext dbContext,
        IAuditOutboxService auditOutboxService)
    {
        _dbContext = dbContext;
        _auditOutboxService = auditOutboxService;
    }

    public async Task<AcademicScheduleDraftResult> EnsureDraftAsync(
        long groupId,
        byte templateId,
        Guid actorUserId,
        CancellationToken cancellationToken = default)
    {
        if (groupId <= 0 || actorUserId == Guid.Empty)
        {
            return AcademicScheduleDraftResult.Failure(
                "Draft.InvalidRequest",
                "La clase o el usuario no es valido.");
        }

        if (templateId <= 0)
        {
            return AcademicScheduleDraftResult.Failure(
                "Draft.InvalidTemplate",
                "Selecciona una plantilla de horario valida.");
        }

        var strategy =
            _dbContext.Database.CreateExecutionStrategy();

        return await strategy.ExecuteAsync(async () =>
        {
            _dbContext.ChangeTracker.Clear();

            await using var transaction =
                await _dbContext.Database.BeginTransactionAsync(
                    IsolationLevel.Serializable,
                    cancellationToken);

            try
            {
                var connection =
                    (SqlConnection)_dbContext.Database.GetDbConnection();

                var sqlTransaction =
                    (SqlTransaction)transaction.GetDbTransaction();

                // Comprobar que la clase existe y esta habilitada.
                // El ciclo puede estar inactivo porque se configura
                // antes de comenzar el siguiente anio escolar.

                const string groupSql = """
                    SELECT gsc.GradoSeccionCicloId
                    FROM dbo.GradoSeccionCiclo AS gsc
                        WITH (UPDLOCK, HOLDLOCK)
                    INNER JOIN dbo.CicloEscolar AS ce
                        ON ce.CicloEscolarId = gsc.CicloEscolarId
                    INNER JOIN dbo.Grado AS g
                        ON g.GradoId = gsc.GradoId
                    WHERE gsc.GradoSeccionCicloId = @GroupId
                      AND gsc.Activo = 1
                      AND g.Activo = 1;
                    """;

                object? groupResult;

                await using (var command =
                    new SqlCommand(groupSql, connection, sqlTransaction))
                {
                    command.Parameters.Add(
                        "@GroupId", SqlDbType.BigInt
                    ).Value = groupId;

                    groupResult =
                        await command.ExecuteScalarAsync(
                            cancellationToken);
                }

                if (groupResult is null || groupResult is DBNull)
                {
                    await transaction.RollbackAsync(cancellationToken);

                    return AcademicScheduleDraftResult.Failure(
                        "Group.NotFound",
                        "La clase no existe o esta inactiva.");
                }

                // Las plantillas actuales tienen siete bloques
                // de CLASE por dia. Los recesos no cuentan.

                const string templateSql = """
                    SELECT COUNT_BIG(*)
                    FROM dbo.PlantillaHorario AS p
                    INNER JOIN dbo.BloqueHorario AS b
                        ON b.PlantillaHorarioId = p.PlantillaHorarioId
                    WHERE p.PlantillaHorarioId = @TemplateId
                      AND p.Activo = 1
                      AND b.Tipo = 'CLASE';
                    """;

                long classBlocks;

                await using (var command =
                    new SqlCommand(
                        templateSql, connection, sqlTransaction))
                {
                    command.Parameters.Add(
                        "@TemplateId", SqlDbType.TinyInt
                    ).Value = templateId;

                    classBlocks = Convert.ToInt64(
                        await command.ExecuteScalarAsync(
                            cancellationToken));
                }

                if (classBlocks != 7)
                {
                    await transaction.RollbackAsync(cancellationToken);

                    return AcademicScheduleDraftResult.Failure(
                        "Draft.InvalidTemplate",
                        "La plantilla debe disponer de siete " +
                        "periodos de clase por dia.");
                }

                // Reutilizar un borrador existente para evitar
                // crear varias versiones por doble clic.

                const string existingSql = """
                    SELECT TOP (1)
                        HorarioAcademicoId,
                        VersionNumero,
                        PlantillaHorarioId
                    FROM dbo.HorarioAcademico
                        WITH (UPDLOCK, HOLDLOCK)
                    WHERE GradoSeccionCicloId = @GroupId
                      AND Estado = 'BORRADOR'
                    ORDER BY VersionNumero DESC;
                    """;

                long existingId = 0;
                short existingVersion = 0;
                byte existingTemplate = 0;

                await using (var command =
                    new SqlCommand(
                        existingSql, connection, sqlTransaction))
                {
                    command.Parameters.Add(
                        "@GroupId", SqlDbType.BigInt
                    ).Value = groupId;

                    await using var reader =
                        await command.ExecuteReaderAsync(
                            cancellationToken);

                    if (await reader.ReadAsync(cancellationToken))
                    {
                        existingId = reader.GetInt64(0);
                        existingVersion = reader.GetInt16(1);
                        existingTemplate = reader.GetByte(2);
                    }
                }

                if (existingId > 0)
                {
                    if (existingTemplate != templateId)
                    {
                        await transaction.RollbackAsync(
                            cancellationToken);

                        return AcademicScheduleDraftResult.Failure(
                            "Draft.TemplateMismatch",
                            "Ya existe un borrador con una " +
                            "plantilla diferente.");
                    }

                    await transaction.CommitAsync(cancellationToken);

                    return AcademicScheduleDraftResult.Success(
                        new AcademicScheduleDraftReadModel(
                            existingId,
                            groupId,
                            existingVersion,
                            existingTemplate,
                            "BORRADOR"),
                        false);
                }

                // Calcular la siguiente version.
                // La operacion esta protegida por transaccion
                // SERIALIZABLE y bloqueo de la clase.

                const string versionSql = """
                    SELECT ISNULL(MAX(VersionNumero), 0)
                    FROM dbo.HorarioAcademico
                    WHERE GradoSeccionCicloId = @GroupId;
                    """;

                int previousVersion;

                await using (var command =
                    new SqlCommand(
                        versionSql, connection, sqlTransaction))
                {
                    command.Parameters.Add(
                        "@GroupId", SqlDbType.BigInt
                    ).Value = groupId;

                    previousVersion = Convert.ToInt32(
                        await command.ExecuteScalarAsync(
                            cancellationToken));
                }

                if (previousVersion >= short.MaxValue)
                {
                    await transaction.RollbackAsync(cancellationToken);

                    return AcademicScheduleDraftResult.Failure(
                        "Draft.VersionLimit",
                        "La clase alcanzo el limite de versiones.");
                }

                short newVersion =
                    checked((short)(previousVersion + 1));

                const string insertSql = """
                    INSERT INTO dbo.HorarioAcademico
                    (
                        GradoSeccionCicloId,
                        VersionNumero,
                        Estado,
                        VigenteDesde,
                        VigenteHasta,
                        CreadoPorUsuarioId,
                        CreadoEnUtc,
                        PlantillaHorarioId
                    )
                    OUTPUT INSERTED.HorarioAcademicoId
                    VALUES
                    (
                        @GroupId,
                        @Version,
                        'BORRADOR',
                        NULL,
                        NULL,
                        @ActorUserId,
                        SYSUTCDATETIME(),
                        @TemplateId
                    );
                    """;

                long scheduleId;

                await using (var command =
                    new SqlCommand(
                        insertSql, connection, sqlTransaction))
                {
                    command.Parameters.Add(
                        "@GroupId", SqlDbType.BigInt
                    ).Value = groupId;

                    command.Parameters.Add(
                        "@Version", SqlDbType.SmallInt
                    ).Value = newVersion;

                    command.Parameters.Add(
                        "@ActorUserId", SqlDbType.UniqueIdentifier
                    ).Value = actorUserId;

                    command.Parameters.Add(
                        "@TemplateId", SqlDbType.TinyInt
                    ).Value = templateId;

                    scheduleId = Convert.ToInt64(
                        await command.ExecuteScalarAsync(
                            cancellationToken));
                }

                var draft = new AcademicScheduleDraftReadModel(
                    scheduleId,
                    groupId,
                    newVersion,
                    templateId,
                    "BORRADOR");

                // Auditoria en la misma transaccion SQL.

                _auditOutboxService.Enqueue(
                    new AuditEvent(
                        EventType: "HorarioAcademicoBorradorCreado",
                        AggregateType: "HorarioAcademico",
                        AggregateId: scheduleId.ToString(),
                        WasSuccessful: true,
                        Before: null,
                        After: draft,
                        ActorUserId: actorUserId,
                        ActorRole: ApplicationRoles.Director));

                await _dbContext.SaveChangesAsync(
                    cancellationToken);

                await transaction.CommitAsync(
                    cancellationToken);

                return AcademicScheduleDraftResult.Success(
                    draft,
                    true);
            }
            catch (SqlException ex)
                when (ex.Number is 2601 or 2627)
            {
                await transaction.RollbackAsync(
                    CancellationToken.None);

                _dbContext.ChangeTracker.Clear();

                return AcademicScheduleDraftResult.Failure(
                    "Draft.Conflict",
                    "Se detecto un conflicto al crear el borrador.");
            }
            catch
            {
                try
                {
                    await transaction.RollbackAsync(
                        CancellationToken.None);
                }
                catch
                {
                    // Mantener la excepcion original.
                }

                _dbContext.ChangeTracker.Clear();
                throw;
            }
        });
    }
}