using CentroEducativo.Identity.Api.Application.Academic;

namespace CentroEducativo.Identity.Api.Application.Abstractions.Academic;

public interface IAcademicScheduleDraftManagementService
{
    Task<AcademicScheduleDraftResult> EnsureDraftAsync(
        long groupId,
        byte templateId,
        Guid actorUserId,
        CancellationToken cancellationToken = default);
}