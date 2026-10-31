namespace CentroEducativo.Identity.Api.Application.StressTesting;

public enum SeedExecutionMode
{
    Rollback = 0,
    Commit = 1
}

public sealed record SeedYearResult(
    short Year,
    int Partition,
    int Rows);

public sealed record SeedStateResult(
    string State,
    int Rows);

public sealed record SeedPersistedResult(
    int Persons,
    int Students,
    int Enrollments,
    int Attendances);

public sealed record SeedDataResult(
    string Mode,
    int SyntheticStudents,
    int SyntheticEnrollments,
    int AttendanceRows,
    long TotalElapsedMilliseconds,
    long BulkCopyElapsedMilliseconds,
    IReadOnlyCollection<SeedYearResult> RowsByYear,
    IReadOnlyCollection<SeedStateResult> RowsByState,
    bool RolledBack,
    SeedPersistedResult PersistedAfterExecution);
