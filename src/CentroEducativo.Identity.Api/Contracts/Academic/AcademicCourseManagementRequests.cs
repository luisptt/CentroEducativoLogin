namespace CentroEducativo.Identity.Api.Contracts.Academic;

public sealed record AssignAcademicCourseRequest(
    short CursoId,
    byte PeriodosSemanalesEsperados);

public sealed record CreateAndAssignAcademicCourseRequest(
    string Codigo,
    string Nombre,
    byte PeriodosSemanalesEsperados);