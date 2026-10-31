namespace CentroEducativo.Identity.Api.Application.Attendance;

public sealed record ApproveAttendanceCorrectionCommand(
    long SolicitudId,
    string? ComentarioResolucion,
    Guid ActorUserId,
    string ActorUserName,
    string ActorRole,
    string CorrelationId);

public sealed record ApprovedAttendanceCorrectionReadModel(
    long SolicitudCorreccionAsistenciaEstudianteId,
    long CorreccionAsistenciaEstudianteId,
    long AsistenciaEstudianteId,
    DateOnly Fecha,
    string EstadoAnterior,
    string EstadoNuevo,
    string EstadoSolicitud,
    string CorrelationId);

public sealed record ApproveAttendanceCorrectionResult(
    bool Succeeded,
    ApprovedAttendanceCorrectionReadModel? Request,
    IReadOnlyCollection<AttendanceWriteError> Errors)
{
    public static ApproveAttendanceCorrectionResult
        Success(
            ApprovedAttendanceCorrectionReadModel request)
        => new(
            true,
            request,
            Array.Empty<AttendanceWriteError>());

    public static ApproveAttendanceCorrectionResult
        Failure(
            string code,
            string message)
        => new(
            false,
            null,
            new[]
            {
                new AttendanceWriteError(
                    code,
                    message)
            });
}
