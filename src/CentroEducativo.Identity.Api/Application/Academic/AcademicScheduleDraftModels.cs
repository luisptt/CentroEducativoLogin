namespace CentroEducativo.Identity.Api.Application.Academic;

public sealed record AcademicScheduleDraftReadModel(
    long HorarioAcademicoId,
    long GradoSeccionCicloId,
    short VersionNumero,
    byte PlantillaHorarioId,
    string Estado);

public sealed record AcademicScheduleDraftResult(
    AcademicScheduleDraftReadModel? Draft,
    bool Created,
    string? ErrorCode,
    string? ErrorMessage)
{
    public bool Succeeded => Draft is not null;

    public static AcademicScheduleDraftResult Success(
        AcademicScheduleDraftReadModel draft,
        bool created)
        => new(draft, created, null, null);

    public static AcademicScheduleDraftResult Failure(
        string code,
        string message)
        => new(null, false, code, message);
}