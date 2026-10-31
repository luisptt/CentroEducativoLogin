using System.Data;

using CentroEducativo.Identity.Api.Application.Abstractions.Reports;
using CentroEducativo.Identity.Api.Application.Reports;

using Microsoft.Data.SqlClient;

namespace CentroEducativo.Identity.Api.Infrastructure.Reports;

public sealed class SqlServerAttendanceReportReadService
    : IAttendanceReportReadService
{
    private readonly string _connectionString;

    public SqlServerAttendanceReportReadService(
        string connectionString
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(
            connectionString
        );

        _connectionString = connectionString;
    }

    private static SqlCommand CreateDailyCommand(
        SqlConnection connection,
        string procedureName,
        short cicloEscolarId,
        DateOnly fecha
    )
    {
        var command = new SqlCommand(
            procedureName,
            connection
        )
        {
            CommandType = CommandType.StoredProcedure,
            CommandTimeout = 30
        };

        command.Parameters.Add(
            "@CicloEscolarId",
            SqlDbType.SmallInt
        ).Value = cicloEscolarId;

        command.Parameters.Add(
            "@Fecha",
            SqlDbType.Date
        ).Value = fecha.ToDateTime(
            TimeOnly.MinValue
        );

        return command;
    }

    public async Task<
        IReadOnlyList<AttendanceCycleModel>>
        GetCyclesAsync(
            CancellationToken cancellationToken
        )
    {
        var cycles =
            new List<AttendanceCycleModel>();

        await using var connection =
            new SqlConnection(_connectionString);

        await connection.OpenAsync(
            cancellationToken
        );

        await using var command =
            new SqlCommand(
                "dbo.SP_DashboardCiclosEscolares",
                connection
            )
            {
                CommandType = CommandType.StoredProcedure,
                CommandTimeout = 30
            };

        await using var reader =
            await command.ExecuteReaderAsync(
                cancellationToken
            );

        while (
            await reader.ReadAsync(
                cancellationToken
            )
        )
        {
            cycles.Add(
                new AttendanceCycleModel(
                    reader.GetInt16(0),
                    reader.GetInt16(1),
                    DateOnly.FromDateTime(
                        reader.GetDateTime(2)
                    ),
                    DateOnly.FromDateTime(
                        reader.GetDateTime(3)
                    )
                )
            );
        }

        return cycles;
    }

    public async Task<
        IReadOnlyList<DailyAttendanceRankingModel>>
        GetDailyRankingAsync(
            short cicloId,
            DateOnly fecha,
            CancellationToken cancellationToken
        )
    {
        var result =
            new List<DailyAttendanceRankingModel>();

        await using var connection =
            new SqlConnection(_connectionString);

        await connection.OpenAsync(
            cancellationToken
        );

        await using var command =
            CreateDailyCommand(
                connection,
                "dbo.SP_DashboardRankingAsistenciaDiaria",
                cicloId,
                fecha
            );

        await using var reader =
            await command.ExecuteReaderAsync(
                cancellationToken
            );

        while (
            await reader.ReadAsync(
                cancellationToken
            )
        )
        {
            result.Add(
                new DailyAttendanceRankingModel(
                    reader.IsDBNull(0)
                        ? null
                        : reader.GetInt64(0),

                    reader.GetInt64(1),
                    reader.GetString(2),
                    reader.GetString(3),
                    reader.GetInt64(4),
                    reader.GetInt64(5),
                    reader.GetInt64(6),
                    reader.GetInt64(7),
                    reader.GetInt64(8),
                    reader.GetInt64(9),
                    reader.GetInt64(10),

                    reader.IsDBNull(11)
                        ? null
                        : reader.GetDecimal(11),

                    reader.GetString(12)
                )
            );
        }

        return result;
    }

    public async Task<
        IReadOnlyList<DailyAbsenceModel>>
        GetDailyAbsencesAsync(
            short cicloId,
            DateOnly fecha,
            long grupoId,
            CancellationToken cancellationToken
        )
    {
        var result =
            new List<DailyAbsenceModel>();

        await using var connection =
            new SqlConnection(_connectionString);

        await connection.OpenAsync(
            cancellationToken
        );

        await using var command =
            CreateDailyCommand(
                connection,
                "dbo.SP_DashboardAusentesAsistenciaDiaria",
                cicloId,
                fecha
            );

        command.Parameters.Add(
            "@GradoSeccionCicloId",
            SqlDbType.BigInt
        ).Value = grupoId;

        await using var reader =
            await command.ExecuteReaderAsync(
                cancellationToken
            );

        while (
            await reader.ReadAsync(
                cancellationToken
            )
        )
        {
            result.Add(
                new DailyAbsenceModel(
                    reader.GetInt64(0),
                    reader.GetInt64(1),

                    reader.IsDBNull(2)
                        ? null
                        : reader.GetString(2),

                    reader.GetString(3),
                    reader.GetString(4),

                    reader.IsDBNull(5)
                        ? null
                        : reader.GetString(5)
                )
            );
        }

        return result;
    }
}