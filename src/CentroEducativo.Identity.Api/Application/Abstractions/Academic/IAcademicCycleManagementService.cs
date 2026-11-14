using CentroEducativo.Identity.Api.Application.Academic;

namespace CentroEducativo.Identity.Api.Application.Abstractions.Academic;

public interface IAcademicCycleManagementService
{
    Task<CreateAcademicCycleResult> CreateAsync(
        CreateAcademicCycleCommand command,
        CancellationToken cancellationToken = default);
}
