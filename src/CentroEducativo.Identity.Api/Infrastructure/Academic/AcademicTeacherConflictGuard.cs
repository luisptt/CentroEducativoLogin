using System.Data;
using Microsoft.Data.SqlClient;

namespace CentroEducativo.Identity.Api.Infrastructure.Academic;

internal static class AcademicTeacherConflictGuard
{
    private const string LockResource =
        "CentroEducativo_HorariosDocentes";

    public static async Task AcquireAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        CancellationToken cancellationToken)
    {
        const string sql = """
            DECLARE @LockResult int;

            EXEC @LockResult = sys.sp_getapplock
                @Resource = N'CentroEducativo_HorariosDocentes',
                @LockMode = N'Exclusive',
                @LockOwner = N'Transaction',
                @LockTimeout = 10000;

            IF @LockResult < 0
            BEGIN
                THROW 51209,
                    'No se pudo obtener el bloqueo docente.',
                    1;
            END;
            """;

        await using var cmd =
            new SqlCommand(sql, connection, transaction);

        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    public static async Task<bool> HasConflictForScheduleAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        long scheduleId,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT CAST(
                CASE
                    WHEN EXISTS
                    (
                        SELECT 1
                        FROM dbo.fn_ConflictosDocentesHorario(
                            @ScheduleId,
                            NULL
                        )
                    )
                    THEN 1
                    ELSE 0
                END AS bit
            );
            """;

        await using var cmd =
            new SqlCommand(sql, connection, transaction);

        cmd.Parameters.Add(
            "@ScheduleId",
            SqlDbType.BigInt
        ).Value = scheduleId;

        object? result =
            await cmd.ExecuteScalarAsync(cancellationToken);

        return result is not null
            && result is not DBNull
            && Convert.ToBoolean(result);
    }

    public static async Task<bool> HasConflictForScheduleSlotAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        long scheduleId,
        long slotId,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT CAST(
                CASE WHEN EXISTS
                (
                    SELECT 1
                    FROM dbo.fn_ConflictosDocentesHorario(
                        @ScheduleId,
                        NULL
                    ) AS conflicto
                    WHERE conflicto.SesionA = @SlotId
                       OR conflicto.SesionB = @SlotId
                )
                THEN 1 ELSE 0 END
                AS bit
            );
            """;

        await using var cmd =
            new SqlCommand(sql, connection, transaction);

        cmd.Parameters.Add(
            "@ScheduleId",
            SqlDbType.BigInt
        ).Value = scheduleId;

        cmd.Parameters.Add(
            "@SlotId",
            SqlDbType.BigInt
        ).Value = slotId;

        var result = await cmd.ExecuteScalarAsync(
            cancellationToken);

        return result is not null
            && result is not DBNull
            && Convert.ToBoolean(result);
    }
    public static async Task<bool> HasConflictForOfferAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        long offerId,
        CancellationToken cancellationToken)
    {
        /*
         * Consulta los horarios que utilizan la oferta
         * cuya asignacion docente acaba de cambiar.
         *
         * Los borradores se comparan contra horarios
         * publicados y contra si mismos. Los borradores
         * independientes no se bloquean entre ellos.
         */

        const string sql = """
            SELECT CAST(
                CASE
                    WHEN EXISTS
                    (
                        SELECT 1
                        FROM dbo.HorarioCurso AS hc
                        INNER JOIN dbo.HorarioAcademico AS ha
                            ON ha.HorarioAcademicoId =
                               hc.HorarioAcademicoId

                        CROSS APPLY
                            dbo.fn_ConflictosDocentesHorario(
                                ha.HorarioAcademicoId,
                                NULL
                            ) AS conflicto

                        WHERE hc.OfertaCursoId = @OfferId
                          AND (
                              conflicto.OfertaA = @OfferId
                              OR conflicto.OfertaB = @OfferId
                          )
                          AND ha.Estado IN
                              ('BORRADOR', 'PUBLICADO')
                    )
                    THEN 1
                    ELSE 0
                END AS bit
            );
            """;

        await using var cmd =
            new SqlCommand(sql, connection, transaction);

        cmd.Parameters.Add(
            "@OfferId",
            SqlDbType.BigInt
        ).Value = offerId;

        object? result =
            await cmd.ExecuteScalarAsync(cancellationToken);

        return result is not null
            && result is not DBNull
            && Convert.ToBoolean(result);
    }
}