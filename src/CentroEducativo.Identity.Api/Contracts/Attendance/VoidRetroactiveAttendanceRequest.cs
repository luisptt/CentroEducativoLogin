namespace CentroEducativo.Identity.Api.Contracts.Attendance;

public sealed record VoidRetroactiveAttendanceRequest(
    string? MotivoAnulacion);