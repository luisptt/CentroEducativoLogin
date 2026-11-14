
namespace CentroEducativo.Identity.Api.SqlIntegrationTests;

public sealed class SqlTestDatabaseGuardTests
{
    [Fact]
    public async Task Conexion_DebeUsarBaseAislada()
    {
        await using var connection =
            await SqlTestDatabaseGuard
                .OpenValidatedAsync();

        Assert.Equal(
            "centro_educativo_auth_tests",
            connection.Database);
    }
}
