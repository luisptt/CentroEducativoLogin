namespace CentroEducativo.Identity.Api.Application.Academic;

public sealed record AcademicCycleReadModel(
    short CicloEscolarId,
    short Anio,
    DateOnly FechaInicio,
    DateOnly FechaFin,
    bool Activo);

public sealed record AcademicGroupReadModel(
    long GradoSeccionCicloId,
    short CicloEscolarId,
    short GradoId,
    string GradoCodigo,
    string GradoNombre,
    short SeccionId,
    string SeccionCodigo,
    string SeccionNombre,
    short? Cupo,
    bool Activo,
    long InscritosActivos);

public sealed record AcademicCourseReadModel(
    long OfertaCursoId,
    short CursoId,
    string Codigo,
    string Nombre,
    byte PeriodosSemanalesEsperados,
    bool Activo,
    long? AsignacionDocenteCursoId,
    long? DocenteId,
    string? DocenteNombre);

public sealed record AcademicTeacherReadModel(
    long DocenteId,
    string CodigoPersonal,
    string UserName,
    string NombreCompleto,
    string? Especialidad,
    bool Activo);