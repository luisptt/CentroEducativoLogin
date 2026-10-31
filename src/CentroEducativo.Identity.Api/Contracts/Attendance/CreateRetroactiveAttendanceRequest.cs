namespace CentroEducativo.Identity.Api.Contracts.Attendance;
public sealed class CreateRetroactiveAttendanceRequest
{
    public long GradoSeccionCicloId { get; init; }
    public DateOnly FechaAsistencia { get; init; }
    public string Motivo { get; init; } = string.Empty;
    public IReadOnlyCollection<RetroactiveAttendanceDetailRequest> Detalle { get; init; } = Array.Empty<RetroactiveAttendanceDetailRequest>();
}
public sealed class RetroactiveAttendanceDetailRequest
{
    public long InscripcionEstudianteId { get; init; }
    public string Estado { get; init; } = string.Empty;
    public string? Observacion { get; init; }
}
