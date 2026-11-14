using System.Data;
using CentroEducativo.Identity.Api.Application.Attendance;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace CentroEducativo.Identity.Api.Infrastructure.Attendance;

public sealed partial class SqlServerAttendanceWriteService
{
    public async Task<RejectAttendanceCorrectionResult>
        RejectCorrectionRequestAsync(
            RejectAttendanceCorrectionCommand command,
            CancellationToken cancellationToken = default)
    {
        if (command.SolicitudId <= 0)
        {
            return RejectAttendanceCorrectionResult.Failure(
                "Attendance.CorrectionRequestInvalid",
                "La solicitud indicada no es valida.");
        }

        string comentario = command.ComentarioResolucion?.Trim()
            ?? string.Empty;

        if (comentario.Length < 10 || comentario.Length > 500)
        {
            return RejectAttendanceCorrectionResult.Failure(
                "Attendance.RejectionReasonInvalid",
                "El motivo de rechazo debe contener entre 10 y 500 caracteres.");
        }

        if (command.ActorRole != "Secretaria")
        {
            return RejectAttendanceCorrectionResult.Failure(
                "Actor.RoleForbidden",
                "Solo Secretaria puede rechazar la solicitud.");
        }

        string connectionString =
            _dbContext.Database.GetConnectionString()
            ?? throw new InvalidOperationException(
                "No existe la conexion SQL Server.");

        try
        {
            await using var connection =
                new SqlConnection(connectionString);

            await connection.OpenAsync(cancellationToken);

            await using var sqlCommand =
                new SqlCommand(
                    "dbo.SP_RechazarCorreccionAsistenciaEstudiante",
                    connection)
                {
                    CommandType = CommandType.StoredProcedure
                };

            sqlCommand.Parameters.Add(
                new SqlParameter("@SolicitudId", SqlDbType.BigInt)
                {
                    Value = command.SolicitudId
                });

            sqlCommand.Parameters.Add(
                new SqlParameter("@ActorUserId", SqlDbType.UniqueIdentifier)
                {
                    Value = command.ActorUserId
                });

            sqlCommand.Parameters.Add(
                new SqlParameter("@ActorUserName", SqlDbType.NVarChar, 256)
                {
                    Value = command.ActorUserName
                });

            sqlCommand.Parameters.Add(
                new SqlParameter("@ActorRole", SqlDbType.NVarChar, 100)
                {
                    Value = command.ActorRole
                });

            sqlCommand.Parameters.Add(
                new SqlParameter("@ComentarioResolucion", SqlDbType.NVarChar, 1000)
                {
                    Value = comentario
                });

            sqlCommand.Parameters.Add(
                new SqlParameter("@CorrelationId", SqlDbType.VarChar, 100)
                {
                    Value = command.CorrelationId
                });

            await using var reader =
                await sqlCommand.ExecuteReaderAsync(cancellationToken);

            if (!await reader.ReadAsync(cancellationToken))
            {
                throw new InvalidOperationException(
                    "El procedimiento de rechazo no devolvio resultado.");
            }

            var rejected = new RejectedAttendanceCorrectionReadModel(
                reader.GetInt64(0),
                reader.GetInt64(1),
                DateOnly.FromDateTime(reader.GetDateTime(2)),
                reader.GetString(3),
                reader.GetGuid(4),
                DateTime.SpecifyKind(
                    reader.GetDateTime(5),
                    DateTimeKind.Utc),
                reader.GetString(6),
                reader.GetString(7));

            return RejectAttendanceCorrectionResult.Success(rejected);
        }
        catch (SqlException exception)
            when (exception.Number >= 51700 &&
                  exception.Number <= 51708)
        {
            return RejectAttendanceCorrectionResult.Failure(
                $"Attendance.SqlRule.{exception.Number}",
                exception.Message);
        }
    }
}
