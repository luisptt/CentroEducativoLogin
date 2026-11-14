using System.Data;
using CentroEducativo.Identity.Api.Application.Abstractions.Academic;
using CentroEducativo.Identity.Api.Application.Abstractions.Auditing;
using CentroEducativo.Identity.Api.Application.Academic;
using CentroEducativo.Identity.Api.Application.Auditing;
using CentroEducativo.Identity.Api.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace CentroEducativo.Identity.Api.Infrastructure.Academic;

public sealed class SqlServerAcademicWriteService
    : IAcademicWriteService
{
    private readonly ApplicationDbContext _dbContext;
    private readonly IAuditOutboxService _auditOutboxService;

    public SqlServerAcademicWriteService(
        ApplicationDbContext dbContext,
        IAuditOutboxService auditOutboxService)
    {
        _dbContext = dbContext;
        _auditOutboxService = auditOutboxService;
    }

    public async Task<AssignTeacherResult>
        AssignTeacherAsync(
            AssignTeacherCommand command,
            CancellationToken cancellationToken = default)
        {
            if (command.OfertaCursoId <= 0)
            {
                return AssignTeacherResult.Failure(
                    "Offer.Invalid",
                    "La oferta de curso no es válida.");
            }

            if (command.DocenteId <= 0)
            {
                return AssignTeacherResult.Failure(
                    "Teacher.Invalid",
                    "El docente no es válido.");
            }

            var executionStrategy =
                _dbContext.Database.CreateExecutionStrategy();

            AssignTeacherResult? finalResult = null;

            await executionStrategy.ExecuteAsync(
                async () =>
                {
                    _dbContext.ChangeTracker.Clear();

                    await using var transaction =
                        await _dbContext.Database
                            .BeginTransactionAsync(
                                IsolationLevel.Serializable,
                                cancellationToken);

                    try
                    {
                        var connection =
                            (SqlConnection)
                            _dbContext.Database.GetDbConnection();

                        var sqlTransaction =
                            (SqlTransaction)
                            transaction.GetDbTransaction();
                        await AcademicTeacherConflictGuard
                            .AcquireAsync(
                                connection,
                                sqlTransaction,
                                cancellationToken);


                        var offer =
                            await GetOfferAsync(
                                connection,
                                sqlTransaction,
                                command.OfertaCursoId,
                                cancellationToken);

                        if (offer is null)
                        {
                            await transaction.RollbackAsync(
                                cancellationToken);

                            finalResult =
                                AssignTeacherResult.Failure(
                                    "Offer.NotFound",
                                    "La oferta de curso no existe.");

                            return;
                        }

                        var hoyGuatemala = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(-6));
                        var cicloFuturo = offer.FechaInicio > hoyGuatemala;

                        if (!offer.OfertaActiva
                            || !offer.GrupoActivo
                            || (!offer.CicloActivo && !cicloFuturo))
                        {
                            await transaction.RollbackAsync(
                                cancellationToken);

                            finalResult =
                                AssignTeacherResult.Failure(
                                    "Offer.Inactive",
                                    "La oferta y el grupo deben estar activos, y el ciclo debe estar activo o ser futuro.");

                            return;
                        }

                        if (command.VigenteDesde
                                < offer.FechaInicio
                            || command.VigenteDesde
                                > offer.FechaFin)
                        {
                            await transaction.RollbackAsync(
                                cancellationToken);

                            finalResult =
                                AssignTeacherResult.Failure(
                                    "Assignment.DateOutsideCycle",
                                    $"La fecha debe estar entre "
                                    + $"{offer.FechaInicio:yyyy-MM-dd} y "
                                    + $"{offer.FechaFin:yyyy-MM-dd}.");

                            return;
                        }

                        bool teacherExists =
                            await IsActiveTeacherAsync(
                                connection,
                                sqlTransaction,
                                command.DocenteId,
                                cancellationToken);

                        if (!teacherExists)
                        {
                            await transaction.RollbackAsync(
                                cancellationToken);

                            finalResult =
                                AssignTeacherResult.Failure(
                                    "Teacher.NotFound",
                                    "El docente no existe o no está activo.");

                            return;
                        }

                        var current =
                            await GetCurrentAssignmentAsync(
                                connection,
                                sqlTransaction,
                                command.OfertaCursoId,
                                cancellationToken);

                        if (current is not null
                            && current.DocenteId
                                == command.DocenteId)
                        {
                            await transaction.RollbackAsync(
                                cancellationToken);

                            finalResult =
                                AssignTeacherResult.Success(
                                    current,
                                    changed: false);

                            return;
                        }

                        if (current is not null
                            && command.VigenteDesde
                                <= current.VigenteDesde)
                        {
                            await transaction.RollbackAsync(
                                cancellationToken);

                            finalResult =
                                AssignTeacherResult.Failure(
                                    "Assignment.InvalidStartDate",
                                    "La nueva asignación debe iniciar "
                                    + "después de la asignación vigente.");

                            return;
                        }

                        if (current is not null)
                        {
                            await CloseCurrentAssignmentAsync(
                                connection,
                                sqlTransaction,
                                current.AsignacionDocenteCursoId,
                                command.VigenteDesde.AddDays(-1),
                                cancellationToken);
                        }

                        var created =
                            await InsertAssignmentAsync(
                                connection,
                                sqlTransaction,
                                command,
                                cancellationToken);

                        
                        if (await AcademicTeacherConflictGuard
                            .HasConflictForOfferAsync(
                                connection,
                                sqlTransaction,
                                command.OfertaCursoId,
                                cancellationToken))
                        {
                            await transaction.RollbackAsync(
                                cancellationToken);

                            finalResult = AssignTeacherResult.Failure(
                                "Assignment.TeacherScheduleConflict",
                                "El docente tiene otra clase en el mismo horario.");

                            return;
                        }
_auditOutboxService.Enqueue(
                            new AuditEvent(
                                EventType:
                                    current is null
                                        ? "AsignacionDocenteCursoCreada"
                                        : "AsignacionDocenteCursoCambiada",
                                AggregateType:
                                    "AsignacionDocenteCurso",
                                AggregateId:
                                    created
                                        .AsignacionDocenteCursoId
                                        .ToString(),
                                WasSuccessful:
                                    true,
                                Before:
                                    current,
                                After:
                                    created,
                                ActorUserId:
                                    command.ActorUserId));

                        await _dbContext.SaveChangesAsync(
                            cancellationToken);

                        await transaction.CommitAsync(
                            cancellationToken);

                        finalResult =
                            AssignTeacherResult.Success(
                                created,
                                changed: true);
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
                            // Se conserva la excepción original.
                        }

                        _dbContext.ChangeTracker.Clear();

                        throw;
                    }
                });

            return finalResult
                ?? throw new InvalidOperationException(
                    "No fue posible determinar "
                    + "el resultado de la asignación.");
        }

    public async Task<PublishScheduleResult>
            PublishScheduleAsync(
                PublishScheduleCommand command,
                CancellationToken cancellationToken = default)
            {
                if (command.HorarioAcademicoId <= 0)
                {
                    return PublishScheduleResult.Failure(
                        "Schedule.Invalid",
                        "El horario académico no es válido.");
                }

                if (command.VigenteDesde == DateOnly.MinValue)
                {
                    return PublishScheduleResult.Failure(
                        "Schedule.InvalidStartDate",
                        "La fecha de vigencia es obligatoria.");
                }

                string? connectionString =
                    _dbContext.Database.GetConnectionString();

                if (string.IsNullOrWhiteSpace(
                        connectionString))
                {
                    throw new InvalidOperationException(
                        "No existe una cadena de conexión "
                        + "para SQL Server.");
                }

                try
                {
                    await using var connection =
                        new SqlConnection(
                            connectionString);

                    await connection.OpenAsync(
                        cancellationToken);

                    await using var sqlCommand =
                        new SqlCommand(
                            "dbo.SP_PublicarHorarioAcademico",
                            connection)
                        {
                            CommandType =
                                CommandType.StoredProcedure
                        };

                    sqlCommand.Parameters.Add(
                        new SqlParameter(
                            "@HorarioAcademicoId",
                            SqlDbType.BigInt)
                        {
                            Value =
                                command.HorarioAcademicoId
                        });

                    sqlCommand.Parameters.Add(
                        new SqlParameter(
                            "@VigenteDesde",
                            SqlDbType.Date)
                        {
                            Value =
                                command.VigenteDesde
                                    .ToDateTime(
                                        TimeOnly.MinValue)
                        });

                    sqlCommand.Parameters.Add(
                        new SqlParameter(
                            "@ActorUserId",
                            SqlDbType.UniqueIdentifier)
                        {
                            Value =
                                command.ActorUserId
                        });

                    sqlCommand.Parameters.Add(
                        new SqlParameter(
                            "@ActorUserName",
                            SqlDbType.NVarChar,
                            256)
                        {
                            Value =
                                command.ActorUserName
                        });

                    sqlCommand.Parameters.Add(
                        new SqlParameter(
                            "@ActorRole",
                            SqlDbType.NVarChar,
                            100)
                        {
                            Value =
                                command.ActorRole
                        });

                    sqlCommand.Parameters.Add(
                        new SqlParameter(
                            "@CorrelationId",
                            SqlDbType.VarChar,
                            100)
                        {
                            Value =
                                command.CorrelationId
                        });

                    await using var reader =
                        await sqlCommand.ExecuteReaderAsync(
                            cancellationToken);

                    if (!await reader.ReadAsync(
                            cancellationToken))
                    {
                        throw new InvalidOperationException(
                            "El procedimiento de publicación "
                            + "no devolvió el horario publicado.");
                    }

                    var published =
                        new PublishedScheduleReadModel(
                            reader.GetInt64(0),
                            reader.GetInt64(1),
                            reader.GetInt16(2),
                            reader.GetString(3),
                            DateOnly.FromDateTime(
                                reader.GetDateTime(4)),
                            reader.IsDBNull(5)
                                ? null
                                : DateOnly.FromDateTime(
                                    reader.GetDateTime(5)));

                    bool changed =
                        reader.GetBoolean(6);

                    return PublishScheduleResult.Success(
                        published,
                        changed);
                }
                catch (SqlException exception)
                    when (
                        exception.Number >= 51200
                        && exception.Number <= 51207)
                {
                    return exception.Number switch
                    {
                        51200 =>
                            PublishScheduleResult.Failure(
                                "Schedule.NotFound",
                                "El horario académico no existe."),

                        51201 =>
                            PublishScheduleResult.Failure(
                                "Schedule.InvalidState",
                                "Solo se puede publicar un horario "
                                + "en estado BORRADOR."),

                        51202 =>
                            PublishScheduleResult.Failure(
                                "Schedule.DateOutsideCycle",
                                "La fecha de vigencia debe estar "
                                + "dentro del ciclo escolar."),

                        51203 =>
                            PublishScheduleResult.Failure(
                                "Schedule.InvalidLogicalBlocks",
                                "El horario debe contener exactamente "
                                + "35 bloques lógicos de clase."),

                        51204 =>
                            PublishScheduleResult.Failure(
                                "Schedule.ActivePublishedExists",
                                "El grupo ya posee un horario "
                                + "publicado vigente."),

                        51205 =>
                            PublishScheduleResult.Failure(
                                "Schedule.InvalidGroupCoverage",
                                "Existe un bloque con cobertura "
                                + "de grupos inválida."),

                        51206 =>
                            PublishScheduleResult.Failure(
                                "Schedule.InvalidGroupPeriods",
                                "Un grupo no recibe exactamente "
                                + "35 períodos semanales."),

                        51207 =>
                            PublishScheduleResult.Failure(
                                "Schedule.InvalidCourseFrequency",
                                "La frecuencia semanal de uno "
                                + "o más cursos no coincide con "
                                + "la oferta académica."),

                        _ =>
                            PublishScheduleResult.Failure(
                                "Schedule.PublishFailed",
                                "No fue posible publicar "
                                + "el horario académico.")
                    };
                }
            }

    private static async Task<OfferContext?>
        GetOfferAsync(
            SqlConnection connection,
            SqlTransaction transaction,
            long ofertaCursoId,
            CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT
                oc.OfertaCursoId,
                oc.Activo,
                gsc.Activo,
                ce.FechaInicio,
                ce.FechaFin,
                ce.Activo
            FROM dbo.OfertaCurso oc
            INNER JOIN dbo.GradoSeccionCiclo gsc
                ON gsc.GradoSeccionCicloId =
                   oc.GradoSeccionCicloId
            INNER JOIN dbo.CicloEscolar ce
                ON ce.CicloEscolarId =
                   gsc.CicloEscolarId
            WHERE oc.OfertaCursoId =
                  @OfertaCursoId;
            """;

        await using var command =
            new SqlCommand(
                sql,
                connection,
                transaction);

        command.Parameters.Add(
            new SqlParameter(
                "@OfertaCursoId",
                SqlDbType.BigInt)
            {
                Value = ofertaCursoId
            });

        await using var reader =
            await command.ExecuteReaderAsync(
                cancellationToken);

        if (!await reader.ReadAsync(
                cancellationToken))
        {
            return null;
        }

        return new OfferContext(
            reader.GetBoolean(1),
            reader.GetBoolean(2),
            DateOnly.FromDateTime(
                reader.GetDateTime(3)),
            DateOnly.FromDateTime(
                reader.GetDateTime(4)),
            reader.GetBoolean(5));
    }

    private static async Task<bool>
        IsActiveTeacherAsync(
            SqlConnection connection,
            SqlTransaction transaction,
            long docenteId,
            CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT TOP (1)
                d.PersonalId
            FROM dbo.Docente d
            INNER JOIN dbo.PersonalInstitucional pi
                ON pi.PersonalId = d.PersonalId
            INNER JOIN dbo.Usuarios u
                ON u.Id = pi.UsuarioId
            WHERE d.PersonalId = @DocenteId
              AND pi.Activo = 1
              AND u.Activo = 1;
            """;

        await using var command =
            new SqlCommand(
                sql,
                connection,
                transaction);

        command.Parameters.Add(
            new SqlParameter(
                "@DocenteId",
                SqlDbType.BigInt)
            {
                Value = docenteId
            });

        object? value =
            await command.ExecuteScalarAsync(
                cancellationToken);

        return value is not null
            && value != DBNull.Value;
    }

    private static async Task<
        AcademicTeacherAssignmentReadModel?>
        GetCurrentAssignmentAsync(
            SqlConnection connection,
            SqlTransaction transaction,
            long ofertaCursoId,
            CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT TOP (1)
                AsignacionDocenteCursoId,
                OfertaCursoId,
                DocenteId,
                VigenteDesde,
                VigenteHasta,
                AsignadoPorUsuarioId,
                AsignadoEnUtc
            FROM dbo.AsignacionDocenteCurso
                WITH (UPDLOCK, HOLDLOCK)
            WHERE OfertaCursoId =
                  @OfertaCursoId
              AND VigenteHasta IS NULL
            ORDER BY
                AsignacionDocenteCursoId DESC;
            """;

        await using var command =
            new SqlCommand(
                sql,
                connection,
                transaction);

        command.Parameters.Add(
            new SqlParameter(
                "@OfertaCursoId",
                SqlDbType.BigInt)
            {
                Value = ofertaCursoId
            });

        await using var reader =
            await command.ExecuteReaderAsync(
                cancellationToken);

        if (!await reader.ReadAsync(
                cancellationToken))
        {
            return null;
        }

        return ReadAssignment(reader);
    }

    private static async Task
        CloseCurrentAssignmentAsync(
            SqlConnection connection,
            SqlTransaction transaction,
            long asignacionId,
            DateOnly vigenteHasta,
            CancellationToken cancellationToken)
    {
        const string sql = """
            UPDATE dbo.AsignacionDocenteCurso
            SET VigenteHasta = @VigenteHasta
            WHERE AsignacionDocenteCursoId =
                  @AsignacionId
              AND VigenteHasta IS NULL;
            """;

        await using var command =
            new SqlCommand(
                sql,
                connection,
                transaction);

        command.Parameters.Add(
            new SqlParameter(
                "@VigenteHasta",
                SqlDbType.Date)
            {
                Value =
                    vigenteHasta.ToDateTime(
                        TimeOnly.MinValue)
            });

        command.Parameters.Add(
            new SqlParameter(
                "@AsignacionId",
                SqlDbType.BigInt)
            {
                Value = asignacionId
            });

        int affected =
            await command.ExecuteNonQueryAsync(
                cancellationToken);

        if (affected != 1)
        {
            throw new InvalidOperationException(
                "No fue posible cerrar la "
                + "asignación docente vigente.");
        }
    }

    private static async Task<
        AcademicTeacherAssignmentReadModel>
        InsertAssignmentAsync(
            SqlConnection connection,
            SqlTransaction transaction,
            AssignTeacherCommand assignment,
            CancellationToken cancellationToken)
    {
        const string sql = """
            INSERT INTO dbo.AsignacionDocenteCurso
            (
                OfertaCursoId,
                DocenteId,
                VigenteDesde,
                VigenteHasta,
                AsignadoPorUsuarioId,
                AsignadoEnUtc
            )
            OUTPUT
                INSERTED.AsignacionDocenteCursoId,
                INSERTED.OfertaCursoId,
                INSERTED.DocenteId,
                INSERTED.VigenteDesde,
                INSERTED.VigenteHasta,
                INSERTED.AsignadoPorUsuarioId,
                INSERTED.AsignadoEnUtc
            VALUES
            (
                @OfertaCursoId,
                @DocenteId,
                @VigenteDesde,
                NULL,
                @ActorUserId,
                SYSUTCDATETIME()
            );
            """;

        await using var command =
            new SqlCommand(
                sql,
                connection,
                transaction);

        command.Parameters.Add(
            new SqlParameter(
                "@OfertaCursoId",
                SqlDbType.BigInt)
            {
                Value =
                    assignment.OfertaCursoId
            });

        command.Parameters.Add(
            new SqlParameter(
                "@DocenteId",
                SqlDbType.BigInt)
            {
                Value =
                    assignment.DocenteId
            });

        command.Parameters.Add(
            new SqlParameter(
                "@VigenteDesde",
                SqlDbType.Date)
            {
                Value =
                    assignment
                        .VigenteDesde
                        .ToDateTime(
                            TimeOnly.MinValue)
            });

        command.Parameters.Add(
            new SqlParameter(
                "@ActorUserId",
                SqlDbType.UniqueIdentifier)
            {
                Value =
                    assignment.ActorUserId
            });

        await using var reader =
            await command.ExecuteReaderAsync(
                cancellationToken);

        if (!await reader.ReadAsync(
                cancellationToken))
        {
            throw new InvalidOperationException(
                "SQL Server no devolvió "
                + "la asignación creada.");
        }

        return ReadAssignment(reader);
    }

    private static
        AcademicTeacherAssignmentReadModel
        ReadAssignment(
            SqlDataReader reader)
    {
        DateOnly? vigenteHasta =
            reader.IsDBNull(4)
                ? null
                : DateOnly.FromDateTime(
                    reader.GetDateTime(4));

        return new AcademicTeacherAssignmentReadModel(
            reader.GetInt64(0),
            reader.GetInt64(1),
            reader.GetInt64(2),
            DateOnly.FromDateTime(
                reader.GetDateTime(3)),
            vigenteHasta,
            reader.GetGuid(5),
            reader.GetDateTime(6));
    }

    private sealed record OfferContext(
        bool OfertaActiva,
        bool GrupoActivo,
        DateOnly FechaInicio,
        DateOnly FechaFin,
        bool CicloActivo);
}