using CentroEducativo.Identity.Api.Application.Academic;

namespace CentroEducativo.Identity.Api.Application.Abstractions.Academic;

public interface IAcademicScheduleReadService
{
    Task<AcademicScheduleReadModel?>
        GetScheduleAsync(
            long gradoSeccionCicloId,
            CancellationToken cancellationToken = default);
}