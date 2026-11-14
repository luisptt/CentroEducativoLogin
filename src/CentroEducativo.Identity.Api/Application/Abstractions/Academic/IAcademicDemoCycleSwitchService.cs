namespace CentroEducativo.Identity.Api.Application.Abstractions.Academic;

public sealed record AcademicDemoCycleSwitchResult(
    bool Succeeded,
    bool Changed,
    short ActiveYear,
    string? ErrorCode,
    string? ErrorMessage)
{
    public static AcademicDemoCycleSwitchResult Success(
        bool changed,
        short activeYear)
        => new(true, changed, activeYear, null, null);

    public static AcademicDemoCycleSwitchResult Failure(
        string code,
        string message)
        => new(false, false, 0, code, message);
}

public interface IAcademicDemoCycleSwitchService
{
    Task<AcademicDemoCycleSwitchResult> SwitchAsync(
        bool activate2027,
        Guid actorUserId,
        CancellationToken cancellationToken = default);
}