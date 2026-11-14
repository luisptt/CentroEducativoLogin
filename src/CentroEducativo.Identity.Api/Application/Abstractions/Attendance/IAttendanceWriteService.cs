using CentroEducativo.Identity.Api.Application.Attendance;

namespace CentroEducativo.Identity.Api.Application.Abstractions.Attendance;

public interface IAttendanceWriteService
{
    Task<CreateRetroactiveAttendanceResult>
        CreateRetroactiveRequestAsync(
            CreateRetroactiveAttendanceCommand command,
            CancellationToken cancellationToken = default);

    Task<ApproveRetroactiveAttendanceResult>
        ApproveRetroactiveRequestAsync(
            ApproveRetroactiveAttendanceCommand command,
            CancellationToken cancellationToken = default);

    Task<CreateAttendanceCorrectionResult>
        CreateCorrectionRequestAsync(
            CreateAttendanceCorrectionCommand command,
            CancellationToken cancellationToken = default);


    Task<ApproveAttendanceCorrectionResult>
        ApproveCorrectionRequestAsync(
            ApproveAttendanceCorrectionCommand command,
            CancellationToken cancellationToken = default);


    Task<RejectAttendanceCorrectionResult>
        RejectCorrectionRequestAsync(
            RejectAttendanceCorrectionCommand command,
            CancellationToken cancellationToken = default);
    Task<VoidRetroactiveAttendanceResult>
        VoidRetroactiveRequestAsync(
            VoidRetroactiveAttendanceCommand command,
            CancellationToken cancellationToken = default);
}
