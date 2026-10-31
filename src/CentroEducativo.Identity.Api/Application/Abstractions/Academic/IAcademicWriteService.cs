using CentroEducativo.Identity.Api.Application.Academic;

namespace CentroEducativo.Identity.Api.Application.Abstractions.Academic;

public interface IAcademicWriteService
{
    Task<AssignTeacherResult> AssignTeacherAsync(
        AssignTeacherCommand command,
        CancellationToken cancellationToken = default);

    Task<PublishScheduleResult> PublishScheduleAsync(
        PublishScheduleCommand command,
        CancellationToken cancellationToken = default);
}