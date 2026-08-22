namespace CentroEducativo.Audit.Worker.Processing;

public interface IAuditOutboxProcessor
{
    Task<int> ProcessBatchAsync(
        CancellationToken cancellationToken);
}