namespace CentroEducativo.Identity.Api.Application.Attendance;

public sealed record RejectAttendanceCorrectionCommand(
    long SolicitudId,
    string ComentarioResolucion,
    Guid ActorUserId,
    string ActorUserName,
    string ActorRole,
    string CorrelationId);

public sealed record RejectedAttendanceCorrectionReadModel(
    long SolicitudCorreccionAsistenciaEstudianteId,
    long AsistenciaEstudianteId,
    DateOnly Fecha,
    string EstadoSolicitud,
    Guid ResueltoPorUsuarioId,
    DateTime ResueltoEnUtc,
    string ComentarioResolucion,
    string CorrelationId);

public sealed record RejectAttendanceCorrectionResult(
    bool Succeeded,
    RejectedAttendanceCorrectionReadModel? Request,
    IReadOnlyCollection<AttendanceWriteError> Errors)
{
    public static RejectAttendanceCorrectionResult Success(
        RejectedAttendanceCorrectionReadModel request)
        => new(
            true,
            request,
            Array.Empty<AttendanceWriteError>());

    public static RejectAttendanceCorrectionResult Failure(
        string code,
        string message)
        => new(
            false,
            null,
            new[]
            {
                new AttendanceWriteError(code, message)
            });
}
