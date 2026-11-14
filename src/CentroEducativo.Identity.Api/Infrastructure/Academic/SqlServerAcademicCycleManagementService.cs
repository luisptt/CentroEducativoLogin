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

public sealed class SqlServerAcademicCycleManagementService
    : IAcademicCycleManagementService
{
    private readonly ApplicationDbContext _dbContext;
    private readonly IAuditOutboxService _auditOutboxService;

    public SqlServerAcademicCycleManagementService(
        ApplicationDbContext dbContext,
        IAuditOutboxService auditOutboxService)
    {
        _dbContext = dbContext;
        _auditOutboxService = auditOutboxService;
    }

    public async Task<CreateAcademicCycleResult> CreateAsync(
        CreateAcademicCycleCommand request,
        CancellationToken cancellationToken = default)
    {
        if (request.Anio < 2000 || request.Anio > 2100)
        {
            return CreateAcademicCycleResult.Failure(
                "Cycle.InvalidYear",
                "El año debe estar entre 2000 y 2100.");
        }

        if (request.FechaInicio.Year != request.Anio ||
            request.FechaFin.Year != request.Anio ||
            request.FechaFin < request.FechaInicio)
        {
            return CreateAcademicCycleResult.Failure(
                "Cycle.InvalidDates",
                "Las fechas deben pertenecer al año indicado y la fecha final no puede ser anterior a la inicial.");
        }

        if (request.ActorUserId == Guid.Empty)
        {
            return CreateAcademicCycleResult.Failure(
                "Cycle.InvalidActor",
                "No se pudo identificar al usuario.");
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
                    (SqlConnection)
                    _dbContext.Database.GetDbConnection();

                var sqlTransaction =
                    (SqlTransaction)
                    transaction.GetDbTransaction();

                const string existsSql = """
                    SELECT COUNT_BIG(*)
                    FROM dbo.CicloEscolar WITH (UPDLOCK, HOLDLOCK)
                    WHERE Anio = @Anio;
                    """;

                await using var existsCommand =
                    new SqlCommand(
                        existsSql,
                        connection,
                        sqlTransaction);

                existsCommand.Parameters.Add(
                    "@Anio",
                    SqlDbType.SmallInt
                ).Value = request.Anio;

                var existing =
                    Convert.ToInt64(
                        await existsCommand.ExecuteScalarAsync(
                            cancellationToken));

                if (existing > 0)
                {
                    await transaction.RollbackAsync(
                        cancellationToken);

                    return CreateAcademicCycleResult.Failure(
                        "Cycle.AlreadyExists",
                        "Ya existe un ciclo escolar para ese año.");
                }

                const string insertSql = """
                    INSERT INTO dbo.CicloEscolar
                    (
                        Anio,
                        FechaInicio,
                        FechaFin,
                        Activo
                    )
                    OUTPUT INSERTED.CicloEscolarId
                    VALUES
                    (
                        @Anio,
                        @FechaInicio,
                        @FechaFin,
                        0
                    );
                    """;

                await using var insertCommand =
                    new SqlCommand(
                        insertSql,
                        connection,
                        sqlTransaction);

                insertCommand.Parameters.Add(
                    "@Anio",
                    SqlDbType.SmallInt
                ).Value = request.Anio;

                insertCommand.Parameters.Add(
                    "@FechaInicio",
                    SqlDbType.Date
                ).Value = request.FechaInicio.ToDateTime(
                    TimeOnly.MinValue);

                insertCommand.Parameters.Add(
                    "@FechaFin",
                    SqlDbType.Date
                ).Value = request.FechaFin.ToDateTime(
                    TimeOnly.MinValue);

                var insertedId =
                    Convert.ToInt16(
                        await insertCommand.ExecuteScalarAsync(
                            cancellationToken));

                var created = new AcademicCycleReadModel(
                    insertedId,
                    request.Anio,
                    request.FechaInicio,
                    request.FechaFin,
                    false);

                _auditOutboxService.Enqueue(
                    new AuditEvent(
                        EventType: "CicloEscolarCreado",
                        AggregateType: "CicloEscolar",
                        AggregateId: insertedId.ToString(),
                        WasSuccessful: true,
                        Before: null,
                        After: created,
                        ActorUserId: request.ActorUserId,
                        ActorRole: "Director"));

                await _dbContext.SaveChangesAsync(
                    cancellationToken);

                await transaction.CommitAsync(
                    cancellationToken);

                return CreateAcademicCycleResult.Success(
                    created);
            }
            catch (SqlException ex) when (
                ex.Number is 2601 or 2627)
            {
                await transaction.RollbackAsync(
                    CancellationToken.None);

                _dbContext.ChangeTracker.Clear();

                return CreateAcademicCycleResult.Failure(
                    "Cycle.AlreadyExists",
                    "El año escolar ya está registrado.");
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
                    // Conservar el error original.
                }

                _dbContext.ChangeTracker.Clear();
                throw;
            }
        });
    }
}
