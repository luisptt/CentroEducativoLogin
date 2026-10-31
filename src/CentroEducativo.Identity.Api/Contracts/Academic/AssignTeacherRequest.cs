namespace CentroEducativo.Identity.Api.Contracts.Academic;

public sealed class AssignTeacherRequest
{
    public long DocenteId { get; init; }

    public DateOnly VigenteDesde { get; init; }
}