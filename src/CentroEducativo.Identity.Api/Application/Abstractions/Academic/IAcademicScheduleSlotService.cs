using CentroEducativo.Identity.Api.Application.Academic;

namespace CentroEducativo.Identity.Api.Application.Abstractions.Academic;

public interface IAcademicScheduleSlotService
{
    Task<AcademicScheduleSlotWriteResult> ChangeAsync(
        long scheduleId,
        byte day,
        byte blockId,
        long? offerId,
        Guid actorId,
        CancellationToken cancellationToken = default);
}