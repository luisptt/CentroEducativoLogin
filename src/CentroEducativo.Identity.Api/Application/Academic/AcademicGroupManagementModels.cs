namespace CentroEducativo.Identity.Api.Application.Academic;

public sealed record AcademicGradeOption(
    short GradoId,
    string NivelEducativo,
    string Codigo,
    string Nombre);

public sealed record AcademicSectionOption(
    short SeccionId,
    string Codigo,
    string Nombre);

public sealed record AcademicGroupCatalogs(
    IReadOnlyList<AcademicGradeOption> Grades,
    IReadOnlyList<AcademicSectionOption> Sections);

public sealed record CreateAcademicGroupCommand(
    short CicloEscolarId,
    short GradoId,
    short SeccionId,
    short? Cupo,
    Guid ActorUserId);

public sealed record CreateAcademicGroupResult(
    AcademicGroupReadModel? Group,
    string? ErrorCode,
    string? ErrorMessage)
{
    public bool Succeeded => Group is not null;

    public static CreateAcademicGroupResult Success(
        AcademicGroupReadModel group)
        => new(group, null, null);

    public static CreateAcademicGroupResult Failure(
        string code,
        string message)
        => new(null, code, message);
}