namespace CentroEducativo.Identity.Api.Contracts.Academic;

public sealed record CreateAcademicCycleRequest(
    short Anio,
    DateOnly FechaInicio,
    DateOnly FechaFin);
