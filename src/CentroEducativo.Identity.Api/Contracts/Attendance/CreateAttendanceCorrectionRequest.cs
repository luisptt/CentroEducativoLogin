namespace CentroEducativo.Identity.Api.Contracts.Attendance;

public sealed class CreateAttendanceCorrectionRequest
{
    public DateOnly Fecha
    {
        get;
        init;
    }

    public long AsistenciaEstudianteId
    {
        get;
        init;
    }

    public string EstadoSolicitado
    {
        get;
        init;
    } = string.Empty;

    public string? ObservacionSolicitada
    {
        get;
        init;
    }

    public string Motivo
    {
        get;
        init;
    } = string.Empty;
}
