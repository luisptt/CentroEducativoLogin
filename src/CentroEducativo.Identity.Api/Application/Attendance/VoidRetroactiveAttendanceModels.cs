namespace CentroEducativo.Identity.Api.Application.Attendance;

public sealed record VoidRetroactiveAttendanceCommand(
    long SolicitudId,
    string MotivoAnulacion,
    Guid ActorUserId,
    string ActorUserName,
    string ActorRole,
    string CorrelationId);

public sealed record VoidedRetroactiveAttendanceReadModel(
    long SolicitudRegistroAsistenciaRetroactivaId,
    string EstadoSolicitud,
    long DetallesConservados,
    string AnuladoPor,
    DateTime AnuladoEnUtc,
    string CorrelationId);

public sealed record VoidRetroactiveAttendanceResult(
    bool Succeeded,
    VoidedRetroactiveAttendanceReadModel? Request,
    IReadOnlyCollection<AttendanceWriteError> Errors)
{
    public static VoidRetroactiveAttendanceResult Success(
        VoidedRetroactiveAttendanceReadModel request)
        => new(
            true,
            request,
            Array.Empty<AttendanceWriteError>());

    public static VoidRetroactiveAttendanceResult Failure(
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