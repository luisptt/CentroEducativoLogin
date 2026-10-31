using System.Data;
using CentroEducativo.Identity.Api.Application.Abstractions.Identity;
using CentroEducativo.Identity.Api.Application.Users;
using CentroEducativo.Identity.Api.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace CentroEducativo.Identity.Api.Infrastructure.Identity;

public sealed class SqlServerUserAdministrationService
    : IUserAdministrationService
{
    private readonly ApplicationDbContext _dbContext;

    public SqlServerUserAdministrationService(
        ApplicationDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<DeactivateUserResult> DeactivateAsync(
        DeactivateUserCommand command,
        CancellationToken cancellationToken = default)
    {
        if (command.UsuarioId == Guid.Empty)
        {
            return DeactivateUserResult.Failure(
                "User.Invalid",
                "El identificador del usuario no es válido.");
        }

        if (command.ActorUserId == Guid.Empty)
        {
            return DeactivateUserResult.Failure(
                "Actor.Invalid",
                "No fue posible identificar al usuario autenticado.");
        }

        string? connectionString =
            _dbContext.Database.GetConnectionString();

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                "No existe una cadena de conexión para SQL Server.");
        }

        try
        {
            await using var connection =
                new SqlConnection(connectionString);

            await connection.OpenAsync(
                cancellationToken);

            await using var sqlCommand =
                new SqlCommand(
                    "dbo.SP_DesactivarUsuario",
                    connection)
                {
                    CommandType =
                        CommandType.StoredProcedure
                };

            sqlCommand.Parameters.Add(
                new SqlParameter(
                    "@UsuarioId",
                    SqlDbType.UniqueIdentifier)
                {
                    Value = command.UsuarioId
                });

            sqlCommand.Parameters.Add(
                new SqlParameter(
                    "@ActorUserId",
                    SqlDbType.UniqueIdentifier)
                {
                    Value = command.ActorUserId
                });

            sqlCommand.Parameters.Add(
                new SqlParameter(
                    "@ActorUserName",
                    SqlDbType.NVarChar,
                    256)
                {
                    Value = command.ActorUserName
                });

            sqlCommand.Parameters.Add(
                new SqlParameter(
                    "@ActorRole",
                    SqlDbType.NVarChar,
                    100)
                {
                    Value = command.ActorRole
                });

            sqlCommand.Parameters.Add(
                new SqlParameter(
                    "@CorrelationId",
                    SqlDbType.VarChar,
                    100)
                {
                    Value = command.CorrelationId
                });

            await using var reader =
                await sqlCommand.ExecuteReaderAsync(
                    cancellationToken);

            if (!await reader.ReadAsync(
                    cancellationToken))
            {
                throw new InvalidOperationException(
                    "El procedimiento de desactivación "
                    + "no devolvió resultado.");
            }

            var user =
                new DeactivatedUserReadModel(
                    reader.GetGuid(0),
                    reader.GetString(1),
                    reader.GetBoolean(2),
                    reader.GetInt32(3),
                    reader.GetString(4));

            return DeactivateUserResult.Success(user);
        }
        catch (SqlException exception)
            when (
                exception.Number >= 51700
                && exception.Number <= 51706)
        {
            return exception.Number switch
            {
                51700 =>
                    DeactivateUserResult.Failure(
                        "Actor.Invalid",
                        exception.Message),

                51701 =>
                    DeactivateUserResult.Failure(
                        "Actor.RoleForbidden",
                        exception.Message),

                51702 =>
                    DeactivateUserResult.Failure(
                        "User.Invalid",
                        exception.Message),

                51703 =>
                    DeactivateUserResult.Failure(
                        "User.NotFound",
                        exception.Message),

                51704 =>
                    DeactivateUserResult.Failure(
                        "User.SelfDeactivateForbidden",
                        exception.Message),

                51705 =>
                    DeactivateUserResult.Failure(
                        "User.AlreadyInactive",
                        exception.Message),

                _ =>
                    DeactivateUserResult.Failure(
                        "User.DeactivationFailed",
                        exception.Message)
            };
        }
    }
}
