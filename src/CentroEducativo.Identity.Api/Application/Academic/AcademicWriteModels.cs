namespace CentroEducativo.Identity.Api.Application.Academic;

public sealed record AssignTeacherCommand(
    long OfertaCursoId,
    long DocenteId,
    DateOnly VigenteDesde,
    Guid ActorUserId);

public sealed record AcademicTeacherAssignmentReadModel(
    long AsignacionDocenteCursoId,
    long OfertaCursoId,
    long DocenteId,
    DateOnly VigenteDesde,
    DateOnly? VigenteHasta,
    Guid AsignadoPorUsuarioId,
    DateTime AsignadoEnUtc);

public sealed record AcademicWriteError(
    string Code,
    string Message);

public sealed record AssignTeacherResult(
    bool Succeeded,
    bool Changed,
    AcademicTeacherAssignmentReadModel? Assignment,
    IReadOnlyCollection<AcademicWriteError> Errors)
{
    public static AssignTeacherResult Success(
        AcademicTeacherAssignmentReadModel assignment,
        bool changed)
    {
        return new AssignTeacherResult(
            true,
            changed,
            assignment,
            Array.Empty<AcademicWriteError>());
    }

    public static AssignTeacherResult Failure(
        string code,
        string message)
    {
        return new AssignTeacherResult(
            false,
            false,
            null,
            new[]
            {
                new AcademicWriteError(
                    code,
                    message)
            });
    }
}

public sealed record PublishScheduleCommand(
    long HorarioAcademicoId,
    DateOnly VigenteDesde,
    Guid ActorUserId,
    string ActorUserName,
    string ActorRole,
    string CorrelationId);

public sealed record PublishedScheduleReadModel(
    long HorarioAcademicoId,
    long GradoSeccionCicloId,
    short VersionNumero,
    string Estado,
    DateOnly VigenteDesde,
    DateOnly? VigenteHasta);

public sealed record PublishScheduleResult(
    bool Succeeded,
    bool Changed,
    PublishedScheduleReadModel? Schedule,
    IReadOnlyCollection<AcademicWriteError> Errors)
{
    public static PublishScheduleResult Success(
        PublishedScheduleReadModel schedule,
        bool changed)
    {
        return new PublishScheduleResult(
            true,
            changed,
            schedule,
            Array.Empty<AcademicWriteError>());
    }

    public static PublishScheduleResult Failure(
        string code,
        string message)
    {
        return new PublishScheduleResult(
            false,
            false,
            null,
            new[]
            {
                new AcademicWriteError(
                    code,
                    message)
            });
    }
}