
using Microsoft.Data.SqlClient;

namespace CentroEducativo.Identity.Api.SqlIntegrationTests;

public static class SqlTestDatabaseGuard
{
    public static async Task<SqlConnection>
        OpenValidatedAsync()
    {
        var rawConnection =
            Environment.GetEnvironmentVariable(
                "CENTRO_AUTH_TESTS_CONNECTION");

        if (string.IsNullOrWhiteSpace(rawConnection))
        {
            throw new InvalidOperationException(
                "Falta la conexion de pruebas SQL.");
        }

        var builder =
            new SqlConnectionStringBuilder(rawConnection);

        if (builder.IntegratedSecurity
            || !string.Equals(
                builder.InitialCatalog,
                "centro_educativo_auth_tests",
                StringComparison.OrdinalIgnoreCase)
            || !string.Equals(
                builder.UserID,
                "centro_auth_tests_runner",
                StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                "La conexion no corresponde al entorno de pruebas.");
        }

        var connection =
            new SqlConnection(builder.ConnectionString);

        try
        {
            await connection.OpenAsync();

            await using var command =
                connection.CreateCommand();

            command.CommandText = """
                SELECT CASE
                    WHEN DB_NAME() = N'centro_educativo_auth_tests'
                     AND ORIGINAL_LOGIN() = N'centro_auth_tests_runner'
                     AND IS_ROLEMEMBER(N'db_datareader') = 1
                     AND IS_ROLEMEMBER(N'db_datawriter') = 1
                     AND IS_ROLEMEMBER(N'db_owner') = 0
                     AND HAS_DBACCESS(N'transaccional_db') = 0
                    THEN 1
                    ELSE 0
                END
                """;

            var result =
                await command.ExecuteScalarAsync();

            if (Convert.ToInt32(result) != 1)
            {
                throw new InvalidOperationException(
                    "La conexion SQL no supero la validacion de seguridad.");
            }

            return connection;
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }
}
