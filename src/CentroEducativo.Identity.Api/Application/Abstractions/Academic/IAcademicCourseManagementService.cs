using CentroEducativo.Identity.Api.Application.Academic;

namespace CentroEducativo.Identity.Api.Application.Abstractions.Academic;

public interface IAcademicCourseManagementService
{
    Task<AcademicCourseCatalog?> GetCatalogAsync(
        long groupId,
        CancellationToken cancellationToken = default);

    Task<AcademicCourseOfferResult> AssignExistingAsync(
        long groupId,
        short courseId,
        byte periods,
        Guid actorUserId,
        CancellationToken cancellationToken = default);

    Task<AcademicCourseOfferResult> CreateAndAssignAsync(
        long groupId,
        string code,
        string name,
        byte periods,
        Guid actorUserId,
        CancellationToken cancellationToken = default);
}