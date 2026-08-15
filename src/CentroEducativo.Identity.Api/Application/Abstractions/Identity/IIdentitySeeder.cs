namespace CentroEducativo.Identity.Api.Application.Abstractions.Identity;

public interface IIdentitySeeder
{
    Task SeedAsync(
        CancellationToken cancellationToken = default);
}