namespace CentroEducativo.Identity.Api.Contracts.Attendance;

public sealed class ApproveRetroactiveAttendanceRequest
{
    public string? ComentarioResolucion
    {
        get;
        init;
    }
}
