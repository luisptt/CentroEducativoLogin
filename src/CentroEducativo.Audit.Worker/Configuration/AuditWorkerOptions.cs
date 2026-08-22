namespace CentroEducativo.Audit.Worker.Configuration;

public sealed class AuditWorkerOptions
{
    public const string SectionName = "AuditWorker";

    public int PollingIntervalSeconds { get; set; } = 5;

    public int BatchSize { get; set; } = 50;

    public int MaximumAttempts { get; set; } = 8;

    public int BaseRetryDelaySeconds { get; set; } = 15;

    public int MaximumRetryDelaySeconds { get; set; } = 900;
}