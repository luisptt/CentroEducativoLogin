using CentroEducativo.Identity.Api.Application.Academic;

namespace CentroEducativo.Identity.Api.Application.Abstractions.Academic;

public interface IAcademicReadService
{
    Task<IReadOnlyCollection<AcademicCycleReadModel>>
        GetCyclesAsync(
            CancellationToken cancellationToken);

    Task<IReadOnlyCollection<AcademicGroupReadModel>>
        GetGroupsAsync(
            short cicloEscolarId,
            CancellationToken cancellationToken);

    Task<IReadOnlyCollection<AcademicCourseReadModel>>
        GetCoursesAsync(
            long gradoSeccionCicloId,
            CancellationToken cancellationToken);

    Task<IReadOnlyCollection<AcademicTeacherReadModel>>
        GetTeachersAsync(
            CancellationToken cancellationToken);
}