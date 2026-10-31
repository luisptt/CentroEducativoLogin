using System.Data;
using CentroEducativo.Identity.Api.Application.Attendance;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace CentroEducativo.Identity.Api.Infrastructure.Attendance;

public sealed partial class SqlServerAttendanceWriteService
{
    public async Task<ApproveAttendanceCorrectionResult>
        ApproveCorrectionRequestAsync(
            ApproveAttendanceCorrectionCommand command,
            CancellationToken cancellationToken = default)
    {
        if (command.SolicitudId <= 0)
        {
            return
                ApproveAttendanceCorrectionResult.Failure(
                    "Attendance.CorrectionRequestInvalid",
                    "La solicitud de corrección indicada "
                    + "no es válida.");
        }

        string? connectionString =
            _dbContext.Database.GetConnectionString();

        if (string.IsNullOrWhiteSpace(
                connectionString))
        {
            throw new InvalidOperationException(
                "No existe una cadena de conexión "
                + "para SQL Server.");
        }

        try
        {
            await using var connection =
                new SqlConnection(
                    connectionString);

            await connection.OpenAsync(
                cancellationToken);

            await using var sqlCommand =
                new SqlCommand(
                    "dbo.SP_AprobarCorreccionAsistenciaEstudiante",
                    connection)
                {
                    CommandType =
                        CommandType.StoredProcedure
                };

            sqlCommand.Parameters.Add(
                new SqlParameter(
                    "@SolicitudId",
                    SqlDbType.BigInt)
                {
                    Value =
                        command.SolicitudId
                });

            sqlCommand.Parameters.Add(
                new SqlParameter(
                    "@ActorUserId",
                    SqlDbType.UniqueIdentifier)
                {
                    Value =
                        command.ActorUserId
                });

            sqlCommand.Parameters.Add(
                new SqlParameter(
                    "@ActorUserName",
                    SqlDbType.NVarChar,
                    256)
                {
                    Value =
                        command.ActorUserName
                });

            sqlCommand.Parameters.Add(
                new SqlParameter(
                    "@ActorRole",
                    SqlDbType.NVarChar,
                    100)
                {
                    Value =
                        command.ActorRole
                });

            sqlCommand.Parameters.Add(
                new SqlParameter(
                    "@ComentarioResolucion",
                    SqlDbType.NVarChar,
                    500)
                {
                    Value =
                        string.IsNullOrWhiteSpace(
                            command.ComentarioResolucion)
                            ? DBNull.Value
                            : command
                                .ComentarioResolucion
                                .Trim()
                });

            sqlCommand.Parameters.Add(
                new SqlParameter(
                    "@CorrelationId",
                    SqlDbType.VarChar,
                    100)
                {
                    Value =
                        command.CorrelationId
                });

            await using var reader =
                await sqlCommand.ExecuteReaderAsync(
                    cancellationToken);

            if (!await reader.ReadAsync(
                    cancellationToken))
            {
                throw new InvalidOperationException(
                    "El procedimiento de aprobación "
                    + "de corrección no devolvió resultado.");
            }

            var approved =
                new ApprovedAttendanceCorrectionReadModel(
                    reader.GetInt64(0),
                    reader.GetInt64(1),
                    reader.GetInt64(2),
                    DateOnly.FromDateTime(
                        reader.GetDateTime(3)),
                    reader.GetString(4),
                    reader.GetString(5),
                    reader.GetString(6),
                    reader.GetString(7));

            return
                ApproveAttendanceCorrectionResult.Success(
                    approved);
        }
        catch (SqlException exception)
            when (
                exception.Number >= 51600
                && exception.Number <= 51610)
        {
            /*
             * Las reglas fuertes permanecen en SQL Server.
             * ASP.NET ya restringe este endpoint al rol
             * Secretaria. El mensaje SQL se conserva para
             * diagnóstico de la regla de negocio rechazada.
             */
            return
                ApproveAttendanceCorrectionResult.Failure(
                    $"Attendance.SqlRule.{exception.Number}",
                    exception.Message);
        }
    }
}
