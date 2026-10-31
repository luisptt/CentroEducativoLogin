namespace CentroEducativo.Identity.Api.Application.Attendance;

public sealed record CreateAttendanceCorrectionCommand(
    DateOnly Fecha,
    long AsistenciaEstudianteId,
    string EstadoSolicitado,
    string? ObservacionSolicitada,
    string Motivo,
    Guid ActorUserId,
    string ActorUserName,
    string ActorRole,
    string CorrelationId);

public sealed record AttendanceCorrectionRequestReadModel(
    long SolicitudCorreccionAsistenciaEstudianteId,
    long AsistenciaEstudianteId,
    DateOnly Fecha,
    string EstadoActual,
    string EstadoSolicitado,
    string EstadoSolicitud,
    string CorrelationId);

public sealed record CreateAttendanceCorrectionResult(
    bool Succeeded,
    AttendanceCorrectionRequestReadModel? Request,
    IReadOnlyCollection<AttendanceWriteError> Errors)
{
    public static CreateAttendanceCorrectionResult
        Success(
            AttendanceCorrectionRequestReadModel request)
        => new(
            true,
            request,
            Array.Empty<AttendanceWriteError>());

    public static CreateAttendanceCorrectionResult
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
