namespace CentroEducativo.Identity.Api.Application.Academic;

public sealed record AcademicCourseCatalogItem(
    short CursoId,
    string Codigo,
    string Nombre,
    bool YaAsignado,
    bool OfertaActiva,
    byte? PeriodosSemanalesEsperados);

public sealed record AcademicCourseCatalog(
    long GradoSeccionCicloId,
    short GradoId,
    string GradoNombre,
    IReadOnlyList<AcademicCourseCatalogItem> Cursos);

public sealed record AcademicCourseOfferCreated(
    long OfertaCursoId,
    long GradoSeccionCicloId,
    short CursoId,
    string Codigo,
    string Nombre,
    byte PeriodosSemanalesEsperados,
    bool Activo);

public sealed record AcademicCourseOfferResult(
    AcademicCourseOfferCreated? Oferta,
    string? ErrorCode,
    string? ErrorMessage)
{
    public bool Succeeded => Oferta is not null;

    public static AcademicCourseOfferResult Success(
        AcademicCourseOfferCreated oferta)
        => new(oferta, null, null);

    public static AcademicCourseOfferResult Failure(
        string code,
        string message)
        => new(null, code, message);
}