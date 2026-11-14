namespace CentroEducativo.Identity.Api.Contracts.Academic;

public sealed record CreateAcademicGroupRequest(
    short CicloEscolarId,
    short GradoId,
    short SeccionId,
    short? Cupo);