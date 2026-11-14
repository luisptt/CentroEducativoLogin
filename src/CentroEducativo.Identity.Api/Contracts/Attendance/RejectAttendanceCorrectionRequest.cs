namespace CentroEducativo.Identity.Api.Contracts.Attendance;

public sealed class RejectAttendanceCorrectionRequest
{
    public string? ComentarioResolucion
    {
        get;
        init;
    }
}
