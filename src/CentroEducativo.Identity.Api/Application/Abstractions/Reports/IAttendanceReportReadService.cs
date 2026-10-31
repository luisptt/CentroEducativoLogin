using CentroEducativo.Identity.Api.Application.Reports;

namespace CentroEducativo.Identity.Api.Application.Abstractions.Reports;

public interface IAttendanceReportReadService
{
    Task<IReadOnlyList<AttendanceCycleModel>>
        GetCyclesAsync(
            CancellationToken cancellationToken
        );

    Task<IReadOnlyList<DailyAttendanceRankingModel>>
        GetDailyRankingAsync(
            short cicloId,
            DateOnly fecha,
            CancellationToken cancellationToken
        );

    Task<IReadOnlyList<DailyAbsenceModel>>
        GetDailyAbsencesAsync(
            short cicloId,
            DateOnly fecha,
            long grupoId,
            CancellationToken cancellationToken
        );
}