using System.Data;
using CentroEducativo.Identity.Api.Application.Attendance;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace CentroEducativo.Identity.Api.Infrastructure.Attendance;

public sealed partial class SqlServerAttendanceWriteService
{
    public async Task<CreateAttendanceCorrectionResult>
        CreateCorrectionRequestAsync(
            CreateAttendanceCorrectionCommand command,
            CancellationToken cancellationToken = default)
    {
        if (command.Fecha == DateOnly.MinValue)
        {
            return
                CreateAttendanceCorrectionResult.Failure(
                    "Attendance.DateInvalid",
                    "La fecha de asistencia es obligatoria.");
        }

        if (command.AsistenciaEstudianteId <= 0)
        {
            return
                CreateAttendanceCorrectionResult.Failure(
                    "Attendance.Invalid",
                    "La asistencia indicada no es válida.");
        }

        if (string.IsNullOrWhiteSpace(
                command.EstadoSolicitado))
        {
            return
                CreateAttendanceCorrectionResult.Failure(
                    "Attendance.StateRequired",
                    "Debe indicar el nuevo estado solicitado.");
        }

        if (string.IsNullOrWhiteSpace(
                command.Motivo))
        {
            return
                CreateAttendanceCorrectionResult.Failure(
                    "Attendance.ReasonRequired",
                    "Debe indicar el motivo de la corrección.");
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
                    "dbo.SP_SolicitarCorreccionAsistenciaEstudiante",
                    connection)
                {
                    CommandType =
                        CommandType.StoredProcedure
                };

            sqlCommand.Parameters.Add(
                new SqlParameter(
                    "@Fecha",
                    SqlDbType.Date)
                {
                    Value =
                        command.Fecha.ToDateTime(
                            TimeOnly.MinValue)
                });

            sqlCommand.Parameters.Add(
                new SqlParameter(
                    "@AsistenciaEstudianteId",
                    SqlDbType.BigInt)
                {
                    Value =
                        command.AsistenciaEstudianteId
                });

            sqlCommand.Parameters.Add(
                new SqlParameter(
                    "@EstadoSolicitado",
                    SqlDbType.VarChar,
                    24)
                {
                    Value =
                        command.EstadoSolicitado.Trim()
                });

            sqlCommand.Parameters.Add(
                new SqlParameter(
                    "@ObservacionSolicitada",
                    SqlDbType.NVarChar,
                    500)
                {
                    Value =
                        string.IsNullOrWhiteSpace(
                            command.ObservacionSolicitada)
                            ? DBNull.Value
                            : command
                                .ObservacionSolicitada
                                .Trim()
                });

            sqlCommand.Parameters.Add(
                new SqlParameter(
                    "@Motivo",
                    SqlDbType.NVarChar,
                    500)
                {
                    Value =
                        command.Motivo.Trim()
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
                    "El procedimiento de solicitud "
                    + "de corrección no devolvió resultado.");
            }

            var created =
                new AttendanceCorrectionRequestReadModel(
                    reader.GetInt64(0),
                    reader.GetInt64(1),
                    DateOnly.FromDateTime(
                        reader.GetDateTime(2)),
                    reader.GetString(3),
                    reader.GetString(4),
                    reader.GetString(5),
                    reader.GetString(6));

            return
                CreateAttendanceCorrectionResult.Success(
                    created);
        }
        catch (SqlException exception)
            when (
                exception.Number >= 51500
                && exception.Number <= 51511)
        {
            /*
             * Las reglas fuertes permanecen en SQL Server.
             * Se conserva el mensaje de negocio emitido por
             * el Stored Procedure sin duplicar su lógica aquí.
             */

            return
                CreateAttendanceCorrectionResult.Failure(
                    $"Attendance.SqlRule.{exception.Number}",
                    exception.Message);
        }
    }
}
