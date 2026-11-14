namespace CentroEducativo.Identity.Api.Application.Academic;

public sealed record CreateAcademicCycleCommand(
    short Anio,
    DateOnly FechaInicio,
    DateOnly FechaFin,
    Guid ActorUserId);

public sealed record CreateAcademicCycleResult(
    AcademicCycleReadModel? Cycle,
    string? ErrorCode,
    string? ErrorMessage)
{
    public bool Succeeded => Cycle is not null;

    public static CreateAcademicCycleResult Success(
        AcademicCycleReadModel cycle)
    {
        return new CreateAcademicCycleResult(
            cycle, null, null);
    }

    public static CreateAcademicCycleResult Failure(
        string code,
        string message)
    {
        return new CreateAcademicCycleResult(
            null, code, message);
    }
}
