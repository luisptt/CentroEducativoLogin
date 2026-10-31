namespace CentroEducativo.Identity.Api.Application.Attendance;

public sealed record RetroactiveAttendanceDetailCommand(
    long InscripcionEstudianteId,
    string Estado,
    string? Observacion);

public sealed record CreateRetroactiveAttendanceCommand(
    long GradoSeccionCicloId,
    DateOnly FechaAsistencia,
    string Motivo,
    IReadOnlyCollection<RetroactiveAttendanceDetailCommand> Detalle,
    Guid ActorUserId,
    string ActorUserName,
    string ActorRole,
    string CorrelationId);

public sealed record RetroactiveAttendanceRequestReadModel(
    long SolicitudRegistroAsistenciaRetroactivaId,
    long GradoSeccionCicloId,
    DateOnly FechaAsistencia,
    string EstadoSolicitud,
    int CantidadEstudiantes,
    string CorrelationId);

public sealed record AttendanceWriteError(
    string Code,
    string Message);

public sealed record CreateRetroactiveAttendanceResult(
    bool Succeeded,
    RetroactiveAttendanceRequestReadModel? Request,
    IReadOnlyCollection<AttendanceWriteError> Errors)
{
    public static CreateRetroactiveAttendanceResult
        Success(
            RetroactiveAttendanceRequestReadModel request)
        => new(
            true,
            request,
            Array.Empty<AttendanceWriteError>());

    public static CreateRetroactiveAttendanceResult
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


/* =========================================================
   F.2 - APROBACIÓN DE SOLICITUD RETROACTIVA
   ========================================================= */

public sealed record ApproveRetroactiveAttendanceCommand(
    long SolicitudId,
    string? ComentarioResolucion,
    Guid ActorUserId,
    string ActorUserName,
    string ActorRole,
    string CorrelationId);

public sealed record ApprovedRetroactiveAttendanceReadModel(
    long SolicitudRegistroAsistenciaRetroactivaId,
    long GradoSeccionCicloId,
    DateOnly FechaAsistencia,
    string EstadoSolicitud,
    int CantidadAsistenciasOficiales,
    string CorrelationId);

public sealed record ApproveRetroactiveAttendanceResult(
    bool Succeeded,
    ApprovedRetroactiveAttendanceReadModel? Request,
    IReadOnlyCollection<AttendanceWriteError> Errors)
{
    public static ApproveRetroactiveAttendanceResult
        Success(
            ApprovedRetroactiveAttendanceReadModel request)
        => new(
            true,
            request,
            Array.Empty<AttendanceWriteError>());

    public static ApproveRetroactiveAttendanceResult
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
