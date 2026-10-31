namespace CentroEducativo.Identity.Api.Application.Academic;

public sealed record AcademicScheduleReadModel(
    AcademicScheduleHeaderReadModel Header,
    IReadOnlyCollection<AcademicScheduleBlockReadModel> Blocks,
    IReadOnlyCollection<AcademicScheduleEntryReadModel> Entries);

public sealed record AcademicScheduleHeaderReadModel(
    long HorarioAcademicoId,
    long GradoSeccionCicloId,
    int VersionNumero,
    string Estado,
    byte PlantillaHorarioId,
    string PlantillaCodigo,
    string PlantillaNombre);

public sealed record AcademicScheduleBlockReadModel(
    byte BloqueHorarioId,
    byte Orden,
    TimeOnly HoraInicio,
    TimeOnly HoraFin,
    string Tipo,
    string Nombre);

public sealed record AcademicScheduleEntryReadModel(
    long HorarioCursoId,
    byte DiaSemana,
    byte BloqueHorarioId,
    long OfertaCursoId,
    string CursoCodigo,
    string CursoNombre,
    byte GrupoHorarioId,
    string GrupoCodigo,
    string GrupoNombre,
    bool EsGrupoCompleto,
    long? DocenteId,
    string? DocenteNombre);