namespace CentroEducativo.Identity.Api.Contracts.Academic;

public sealed record SaveAcademicScheduleSlotRequest(
    byte DiaSemana,
    byte BloqueHorarioId,
    long OfertaCursoId);