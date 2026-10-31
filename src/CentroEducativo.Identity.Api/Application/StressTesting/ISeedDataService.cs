namespace CentroEducativo.Identity.Api.Application.StressTesting;

public interface ISeedDataService
{
    Task<SeedDataResult> ExecuteAsync(
        Guid actorUserId,
        SeedExecutionMode mode,
        CancellationToken cancellationToken = default);
}
