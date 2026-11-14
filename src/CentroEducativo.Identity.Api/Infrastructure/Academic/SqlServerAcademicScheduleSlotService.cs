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

public sealed class SqlServerAcademicScheduleSlotService
    : IAcademicScheduleSlotService
{
    private readonly ApplicationDbContext _db;
    private readonly IAuditOutboxService _outbox;

    public SqlServerAcademicScheduleSlotService(
        ApplicationDbContext db,
        IAuditOutboxService outbox)
    {
        _db = db;
        _outbox = outbox;
    }

    public async Task<AcademicScheduleSlotWriteResult> ChangeAsync(
        long scheduleId,
        byte day,
        byte blockId,
        long? offerId,
        Guid actorId,
        CancellationToken cancellationToken = default)
    {
        if (scheduleId <= 0 ||
            day < 1 || day > 5 ||
            blockId == 0 ||
            actorId == Guid.Empty ||
            (offerId.HasValue && offerId.Value <= 0))
        {
            return AcademicScheduleSlotWriteResult.Failure(
                "Slot.Invalid",
                "El horario, día, bloque o curso no es válido.");
        }

        var strategy = _db.Database.CreateExecutionStrategy();

        return await strategy.ExecuteAsync(async () =>
        {
            _db.ChangeTracker.Clear();

            await using var tx =
                await _db.Database.BeginTransactionAsync(
                    IsolationLevel.Serializable,
                    cancellationToken);

            try
            {
                var connection =
                    (SqlConnection)_db.Database.GetDbConnection();

                var transaction =
                    (SqlTransaction)tx.GetDbTransaction();
                await AcademicTeacherConflictGuard
                    .AcquireAsync(
                        connection,
                        transaction,
                        cancellationToken);


                // ======================================
                // 1. CABECERA EN BORRADOR
                // ======================================

                const string headerSql = """
                    SELECT PlantillaHorarioId
                    FROM dbo.HorarioAcademico
                        WITH (UPDLOCK, HOLDLOCK)
                    WHERE HorarioAcademicoId = @ScheduleId
                      AND Estado = 'BORRADOR';
                    """;

                object? header;

                await using (var cmd =
                    new SqlCommand(headerSql, connection, transaction))
                {
                    Add(cmd, "@ScheduleId",
                        SqlDbType.BigInt, scheduleId);

                    header = await cmd.ExecuteScalarAsync(
                        cancellationToken);
                }

                if (header is null || header is DBNull)
                {
                    await tx.RollbackAsync(cancellationToken);

                    return AcademicScheduleSlotWriteResult.Failure(
                        "Draft.NotEditable",
                        "El horario no existe o ya no es BORRADOR.");
                }

                byte templateId = Convert.ToByte(header);

                // ======================================
                // 2. COMPROBAR BLOQUE DE CLASE
                // ======================================

                const string blockSql = """
                    SELECT COUNT_BIG(*)
                    FROM dbo.BloqueHorario AS b
                    INNER JOIN dbo.PlantillaHorario AS p
                      ON p.PlantillaHorarioId = b.PlantillaHorarioId
                    WHERE b.BloqueHorarioId = @BlockId
                      AND b.PlantillaHorarioId = @TemplateId
                      AND b.Tipo = 'CLASE'
                      AND p.Activo = 1;
                    """;

                await using (var cmd =
                    new SqlCommand(blockSql, connection, transaction))
                {
                    Add(cmd, "@BlockId",
                        SqlDbType.TinyInt, blockId);

                    Add(cmd, "@TemplateId",
                        SqlDbType.TinyInt, templateId);

                    var found = Convert.ToInt64(
                        await cmd.ExecuteScalarAsync(cancellationToken));

                    if (found != 1)
                    {
                        await tx.RollbackAsync(cancellationToken);

                        return AcademicScheduleSlotWriteResult.Failure(
                            "Slot.InvalidBlock",
                            "El bloque no pertenece a la plantilla " +
                            "o corresponde a un receso.");
                    }
                }

                // ======================================
                // 3. LOCALIZAR GRUPO COMPLETO
                // ======================================

                const string fullGroupSql = """
                    SELECT TOP (1) GrupoHorarioId
                    FROM dbo.GrupoHorario
                    WHERE EsGrupoCompleto = 1
                      AND Activo = 1;
                    """;

                byte fullGroupId;

                await using (var cmd =
                    new SqlCommand(fullGroupSql, connection, transaction))
                {
                    var value = await cmd.ExecuteScalarAsync(
                        cancellationToken);

                    if (value is null || value is DBNull)
                    {
                        await tx.RollbackAsync(cancellationToken);

                        return AcademicScheduleSlotWriteResult.Failure(
                            "Slot.GroupUnavailable",
                            "No está disponible el grupo completo.");
                    }

                    fullGroupId = Convert.ToByte(value);
                }

                // Esta primera versión no modifica horarios
                // que ya utilicen subdivisiones de grupos.

                const string subgroupSql = """
                    SELECT TOP (1) hc.HorarioCursoId
                    FROM dbo.HorarioCurso AS hc
                    INNER JOIN dbo.GrupoHorario AS gh
                      ON gh.GrupoHorarioId = hc.GrupoHorarioId
                    WHERE hc.HorarioAcademicoId = @ScheduleId
                      AND gh.EsGrupoCompleto = 0;
                    """;

                await using (var cmd =
                    new SqlCommand(subgroupSql, connection, transaction))
                {
                    Add(cmd, "@ScheduleId",
                        SqlDbType.BigInt, scheduleId);

                    var found = await cmd.ExecuteScalarAsync(
                        cancellationToken);

                    if (found is not null)
                    {
                        await tx.RollbackAsync(cancellationToken);

                        return AcademicScheduleSlotWriteResult.Failure(
                            "Slot.SubgroupsNotSupported",
                            "Este borrador utiliza subgrupos. " +
                            "Requiere el editor de subgrupos.");
                    }
                }

                // ======================================
                // 4. CONSULTAR CELDA EXISTENTE
                // ======================================

                const string currentSql = """
                    SELECT TOP (1)
                        HorarioCursoId,
                        OfertaCursoId
                    FROM dbo.HorarioCurso
                        WITH (UPDLOCK, HOLDLOCK)
                    WHERE HorarioAcademicoId = @ScheduleId
                      AND DiaSemana = @Day
                      AND BloqueHorarioId = @BlockId
                      AND GrupoHorarioId = @GroupId;
                    """;

                long? existingSlotId = null;
                long? existingOfferId = null;

                await using (var cmd =
                    new SqlCommand(currentSql, connection, transaction))
                {
                    AddSlotParameters(
                        cmd, scheduleId, day, blockId, fullGroupId);

                    await using var reader =
                        await cmd.ExecuteReaderAsync(cancellationToken);

                    if (await reader.ReadAsync(cancellationToken))
                    {
                        existingSlotId = reader.GetInt64(0);
                        existingOfferId = reader.GetInt64(1);
                    }
                }

                if (existingOfferId == offerId)
                {
                    await tx.CommitAsync(cancellationToken);

                    return AcademicScheduleSlotWriteResult.Success(
                        false, existingSlotId);
                }

                // ======================================
                // 5. VALIDAR CURSO Y FRECUENCIA
                // ======================================

                if (offerId.HasValue)
                {
                    const string offerSql = """
                        SELECT o.PeriodosSemanalesEsperados
                        FROM dbo.OfertaCurso AS o
                        INNER JOIN dbo.HorarioAcademico AS h
                          ON h.GradoSeccionCicloId =
                             o.GradoSeccionCicloId
                        WHERE h.HorarioAcademicoId = @ScheduleId
                          AND o.OfertaCursoId = @OfferId
                          AND o.Activo = 1;
                        """;

                    byte expected;

                    await using (var cmd =
                        new SqlCommand(offerSql, connection, transaction))
                    {
                        Add(cmd, "@ScheduleId",
                            SqlDbType.BigInt, scheduleId);

                        Add(cmd, "@OfferId",
                            SqlDbType.BigInt, offerId.Value);

                        var value = await cmd.ExecuteScalarAsync(
                            cancellationToken);

                        if (value is null || value is DBNull)
                        {
                            await tx.RollbackAsync(cancellationToken);

                            return AcademicScheduleSlotWriteResult.Failure(
                                "Slot.OfferInvalid",
                                "El curso no está ofertado " +
                                "para esta clase.");
                        }

                        expected = Convert.ToByte(value);
                    }

                    const string countSql = """
                        SELECT COUNT_BIG(*)
                        FROM dbo.HorarioCurso
                        WHERE HorarioAcademicoId = @ScheduleId
                          AND OfertaCursoId = @OfferId
                          AND GrupoHorarioId = @GroupId;
                        """;

                    await using (var cmd =
                        new SqlCommand(countSql, connection, transaction))
                    {
                        Add(cmd, "@ScheduleId",
                            SqlDbType.BigInt, scheduleId);

                        Add(cmd, "@OfferId",
                            SqlDbType.BigInt, offerId.Value);

                        Add(cmd, "@GroupId",
                            SqlDbType.TinyInt, fullGroupId);

                        var assigned = Convert.ToInt64(
                            await cmd.ExecuteScalarAsync(
                                cancellationToken));

                        if (assigned >= expected)
                        {
                            await tx.RollbackAsync(cancellationToken);

                            return AcademicScheduleSlotWriteResult.Failure(
                                "Slot.PeriodLimit",
                                "El curso ya alcanzó su cantidad " +
                                "de períodos semanales.");
                        }
                    }
                }

                // ======================================
                // 6. INSERTAR, REEMPLAZAR O ELIMINAR
                // ======================================

                long? resultSlotId = existingSlotId;

                if (!offerId.HasValue)
                {
                    if (existingSlotId.HasValue)
                    {
                        const string deleteSql = """
                            DELETE FROM dbo.HorarioCurso
                            WHERE HorarioCursoId = @SlotId;
                            """;

                        await using var cmd =
                            new SqlCommand(
                                deleteSql, connection, transaction);

                        Add(cmd, "@SlotId", SqlDbType.BigInt,
                            existingSlotId.Value);

                        await cmd.ExecuteNonQueryAsync(cancellationToken);
                    }

                    resultSlotId = null;
                }
                else if (existingSlotId.HasValue)
                {
                    const string updateSql = """
                        UPDATE dbo.HorarioCurso
                        SET OfertaCursoId = @OfferId
                        WHERE HorarioCursoId = @SlotId;
                        """;

                    await using var cmd =
                        new SqlCommand(
                            updateSql, connection, transaction);

                    Add(cmd, "@OfferId", SqlDbType.BigInt,
                        offerId.Value);

                    Add(cmd, "@SlotId", SqlDbType.BigInt,
                        existingSlotId.Value);

                    await cmd.ExecuteNonQueryAsync(cancellationToken);
                }
                else
                {
                    const string insertSql = """
                        INSERT INTO dbo.HorarioCurso
                        (
                            HorarioAcademicoId,
                            OfertaCursoId,
                            DiaSemana,
                            BloqueHorarioId,
                            PlantillaHorarioId,
                            GrupoHorarioId
                        )
                        VALUES
                        (
                            @ScheduleId,
                            @OfferId,
                            @Day,
                            @BlockId,
                            @TemplateId,
                            @GroupId
                        );

                        SELECT CONVERT(bigint, SCOPE_IDENTITY());
                        """;

                    await using var cmd =
                        new SqlCommand(
                            insertSql, connection, transaction);

                    AddSlotParameters(
                        cmd, scheduleId, day, blockId, fullGroupId);

                    Add(cmd, "@OfferId",
                        SqlDbType.BigInt, offerId.Value);

                    Add(cmd, "@TemplateId",
                        SqlDbType.TinyInt, templateId);

                    resultSlotId = Convert.ToInt64(
                        await cmd.ExecuteScalarAsync(
                            cancellationToken));
                }

                // ======================================
                // 7. AUDITORÍA OUTBOX
                // ======================================

                object? before = existingSlotId.HasValue
                    ? new
                    {
                        HorarioCursoId = existingSlotId,
                        HorarioAcademicoId = scheduleId,
                        OfertaCursoId = existingOfferId,
                        DiaSemana = day,
                        BloqueHorarioId = blockId,
                        GrupoHorarioId = fullGroupId
                    }
                    : null;

                object? after = offerId.HasValue
                    ? new
                    {
                        HorarioCursoId = resultSlotId,
                        HorarioAcademicoId = scheduleId,
                        OfertaCursoId = offerId,
                        DiaSemana = day,
                        BloqueHorarioId = blockId,
                        GrupoHorarioId = fullGroupId
                    }
                    : null;

                string eventType = !offerId.HasValue
                    ? "HorarioCursoEliminado"
                    : existingSlotId.HasValue
                        ? "HorarioCursoActualizado"
                        : "HorarioCursoAsignado";

                
                if (resultSlotId.HasValue &&
                    await AcademicTeacherConflictGuard
                        .HasConflictForScheduleSlotAsync(
                            connection,
                            transaction,
                            scheduleId,
                            resultSlotId.Value,
                            cancellationToken))
                {
                    await tx.RollbackAsync(cancellationToken);

                    return AcademicScheduleSlotWriteResult.Failure(
                        "Slot.TeacherScheduleConflict",
                        "El docente tiene otra clase en el mismo horario.");
                }
_outbox.Enqueue(
                    new AuditEvent(
                        EventType: eventType,
                        AggregateType: "HorarioCurso",
                        AggregateId:
                            (resultSlotId ?? existingSlotId)!.Value
                                .ToString(),
                        WasSuccessful: true,
                        Before: before,
                        After: after,
                        ActorUserId: actorId,
                        ActorRole: ApplicationRoles.Director));

                await _db.SaveChangesAsync(cancellationToken);
                await tx.CommitAsync(cancellationToken);

                return AcademicScheduleSlotWriteResult.Success(
                    true, resultSlotId);
            }
            catch (SqlException ex) when (
                ex.Number is 2601 or 2627 or 51138 or 51139)
            {
                await tx.RollbackAsync(CancellationToken.None);
                _db.ChangeTracker.Clear();

                return AcademicScheduleSlotWriteResult.Failure(
                    "Slot.Conflict",
                    "La celda está ocupada o existe " +
                    "un conflicto de grupos.");
            }
            catch
            {
                try
                {
                    await tx.RollbackAsync(CancellationToken.None);
                }
                catch
                {
                    // Conservar el error original.
                }

                _db.ChangeTracker.Clear();
                throw;
            }
        });
    }

    private static void Add(
        SqlCommand command,
        string name,
        SqlDbType type,
        object value)
    {
        command.Parameters.Add(name, type).Value = value;
    }

    private static void AddSlotParameters(
        SqlCommand command,
        long scheduleId,
        byte day,
        byte blockId,
        byte groupId)
    {
        Add(command, "@ScheduleId",
            SqlDbType.BigInt, scheduleId);

        Add(command, "@Day",
            SqlDbType.TinyInt, day);

        Add(command, "@BlockId",
            SqlDbType.TinyInt, blockId);

        Add(command, "@GroupId",
            SqlDbType.TinyInt, groupId);
    }
}