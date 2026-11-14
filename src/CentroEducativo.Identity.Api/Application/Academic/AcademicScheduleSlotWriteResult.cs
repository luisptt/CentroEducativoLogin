namespace CentroEducativo.Identity.Api.Application.Academic;

public sealed record AcademicScheduleSlotWriteResult(
    bool Succeeded,
    bool Changed,
    long? HorarioCursoId,
    string? ErrorCode,
    string? ErrorMessage)
{
    public static AcademicScheduleSlotWriteResult Success(
        bool changed,
        long? id)
        => new(true, changed, id, null, null);

    public static AcademicScheduleSlotWriteResult Failure(
        string code,
        string message)
        => new(false, false, null, code, message);
}