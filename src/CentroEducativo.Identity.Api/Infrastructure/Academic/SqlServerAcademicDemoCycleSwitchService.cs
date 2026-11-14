using System.Data;
using CentroEducativo.Identity.Api.Application.Abstractions.Academic;
using CentroEducativo.Identity.Api.Application.Abstractions.Auditing;
using CentroEducativo.Identity.Api.Application.Auditing;
using CentroEducativo.Identity.Api.Domain.Constants;
using CentroEducativo.Identity.Api.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace CentroEducativo.Identity.Api.Infrastructure.Academic;

public sealed class SqlServerAcademicDemoCycleSwitchService
    : IAcademicDemoCycleSwitchService
{
    private readonly ApplicationDbContext _db;
    private readonly IAuditOutboxService _outbox;

    public SqlServerAcademicDemoCycleSwitchService(
        ApplicationDbContext db,
        IAuditOutboxService outbox)
    {
        _db = db;
        _outbox = outbox;
    }

    public async Task<AcademicDemoCycleSwitchResult> SwitchAsync(
        bool activate2027,
        Guid actorUserId,
        CancellationToken cancellationToken = default)
    {
        if (actorUserId == Guid.Empty)
        {
            return AcademicDemoCycleSwitchResult.Failure(
                "Demo.InvalidActor",
                "No se identifico al administrador.");
        }

        short fromYear = activate2027
            ? (short)2026
            : (short)2027;

        short toYear = activate2027
            ? (short)2027
            : (short)2026;

        var strategy = _db.Database.CreateExecutionStrategy();

        return await strategy.ExecuteAsync(async () =>
        {
            _db.ChangeTracker.Clear();

            await using var transaction =
                await _db.Database.BeginTransactionAsync(
                    IsolationLevel.Serializable,
                    cancellationToken);

            try
            {
                var connection =
                    (SqlConnection)_db.Database.GetDbConnection();

                var sqlTransaction =
                    (SqlTransaction)transaction.GetDbTransaction();

                const string cyclesSql = """
                    SELECT
                        CicloEscolarId,
                        Anio,
                        Activo
                    FROM dbo.CicloEscolar
                        WITH (UPDLOCK, HOLDLOCK)
                    WHERE Anio IN (2026, 2027)
                    ORDER BY Anio;
                    """;

                var cycles =
                    new Dictionary<short, (short Id, bool Active)>();

                await using (var command =
                    new SqlCommand(
                        cyclesSql,
                        connection,
                        sqlTransaction))
                {
                    await using var reader =
                        await command.ExecuteReaderAsync(
                            cancellationToken);

                    while (await reader.ReadAsync(
                        cancellationToken))
                    {
                        short id = reader.GetInt16(0);
                        short year = reader.GetInt16(1);
                        bool active = reader.GetBoolean(2);

                        cycles[year] = (id, active);
                    }
                }

                if (!cycles.TryGetValue(fromYear, out var fromCycle)
                    || !cycles.TryGetValue(toYear, out var toCycle))
                {
                    await transaction.RollbackAsync(
                        cancellationToken);

                    return AcademicDemoCycleSwitchResult.Failure(
                        "Demo.CycleMissing",
                        "No se encontraron ambos ciclos escolares.");
                }

                const string activeCountSql = """
                    SELECT COUNT_BIG(*)
                    FROM dbo.CicloEscolar
                        WITH (UPDLOCK, HOLDLOCK)
                    WHERE Activo = 1;
                    """;

                long activeCount;

                await using (var command =
                    new SqlCommand(
                        activeCountSql,
                        connection,
                        sqlTransaction))
                {
                    activeCount = Convert.ToInt64(
                        await command.ExecuteScalarAsync(
                            cancellationToken));
                }

                if (activeCount != 1)
                {
                    await transaction.RollbackAsync(
                        cancellationToken);

                    return AcademicDemoCycleSwitchResult.Failure(
                        "Demo.UnexpectedActiveState",
                        "Se esperaba exactamente un ciclo activo.");
                }

                // Operacion repetida: no duplicar cambios
                // ni eventos de auditoria.

                if (!fromCycle.Active && toCycle.Active)
                {
                    await transaction.CommitAsync(
                        cancellationToken);

                    return AcademicDemoCycleSwitchResult.Success(
                        false,
                        toYear);
                }

                if (!fromCycle.Active || toCycle.Active)
                {
                    await transaction.RollbackAsync(
                        cancellationToken);

                    return AcademicDemoCycleSwitchResult.Failure(
                        "Demo.UnexpectedActiveState",
                        "Los ciclos no tienen el estado esperado " +
                        "para efectuar el cambio.");
                }

                // La restriccion SQL permite solo un ciclo activo.
                // Ambas actualizaciones se ejecutan dentro de
                // una misma transaccion SERIALIZABLE.

                const string deactivateSql = """
                    UPDATE dbo.CicloEscolar
                    SET Activo = 0
                    WHERE Anio = @Year
                      AND Activo = 1;
                    """;

                await using (var command =
                    new SqlCommand(
                        deactivateSql,
                        connection,
                        sqlTransaction))
                {
                    command.Parameters.Add(
                        "@Year",
                        SqlDbType.SmallInt
                    ).Value = fromYear;

                    int affected =
                        await command.ExecuteNonQueryAsync(
                            cancellationToken);

                    if (affected != 1)
                    {
                        throw new InvalidOperationException(
                            "No se pudo desactivar el ciclo origen.");
                    }
                }

                const string activateSql = """
                    UPDATE dbo.CicloEscolar
                    SET Activo = 1
                    WHERE Anio = @Year
                      AND Activo = 0;
                    """;

                await using (var command =
                    new SqlCommand(
                        activateSql,
                        connection,
                        sqlTransaction))
                {
                    command.Parameters.Add(
                        "@Year",
                        SqlDbType.SmallInt
                    ).Value = toYear;

                    int affected =
                        await command.ExecuteNonQueryAsync(
                            cancellationToken);

                    if (affected != 1)
                    {
                        throw new InvalidOperationException(
                            "No se pudo activar el ciclo destino.");
                    }
                }

                string reason = activate2027
                    ? "Demostracion excepcional del ciclo 2027"
                    : "Restauracion posterior a la demostracion";

                _outbox.Enqueue(
                    new AuditEvent(
                        EventType: "CicloEscolarDemoDesactivado",
                        AggregateType: "CicloEscolar",
                        AggregateId: fromCycle.Id.ToString(),
                        WasSuccessful: true,
                        Before: new
                        {
                            Anio = fromYear,
                            Activo = true
                        },
                        After: new
                        {
                            Anio = fromYear,
                            Activo = false,
                            Motivo = reason
                        },
                        ActorUserId: actorUserId,
                        ActorRole: ApplicationRoles.Administrator));

                _outbox.Enqueue(
                    new AuditEvent(
                        EventType: "CicloEscolarDemoActivado",
                        AggregateType: "CicloEscolar",
                        AggregateId: toCycle.Id.ToString(),
                        WasSuccessful: true,
                        Before: new
                        {
                            Anio = toYear,
                            Activo = false
                        },
                        After: new
                        {
                            Anio = toYear,
                            Activo = true,
                            Motivo = reason
                        },
                        ActorUserId: actorUserId,
                        ActorRole: ApplicationRoles.Administrator));

                await _db.SaveChangesAsync(cancellationToken);

                await transaction.CommitAsync(cancellationToken);

                return AcademicDemoCycleSwitchResult.Success(
                    true,
                    toYear);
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
                    // Conservar la excepcion original.
                }

                _db.ChangeTracker.Clear();
                throw;
            }
        });
    }
}