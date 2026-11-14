using CentroEducativo.Identity.Api.Application.Academic;

namespace CentroEducativo.Identity.Api.Application.Abstractions.Academic;

public interface IAcademicGroupManagementService
{
    Task<AcademicGroupCatalogs> GetCatalogsAsync(
        CancellationToken cancellationToken = default);

    Task<CreateAcademicGroupResult> CreateAsync(
        CreateAcademicGroupCommand command,
        CancellationToken cancellationToken = default);
}