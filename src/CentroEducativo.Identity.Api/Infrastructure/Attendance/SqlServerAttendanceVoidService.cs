using System.Data;
using CentroEducativo.Identity.Api.Application.Attendance;
using CentroEducativo.Identity.Api.Domain.Constants;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace CentroEducativo.Identity.Api.Infrastructure.Attendance;

public sealed partial class SqlServerAttendanceWriteService
{
    public async Task<VoidRetroactiveAttendanceResult>
        VoidRetroactiveRequestAsync(
            VoidRetroactiveAttendanceCommand command,
            CancellationToken cancellationToken = default)
    {
        if (command.SolicitudId <= 0)
        {
            return VoidRetroactiveAttendanceResult.Failure(
                "Attendance.VoidRequestInvalid",
                "La solicitud indicada no es valida.");
        }

        if (string.IsNullOrWhiteSpace(command.MotivoAnulacion))
        {
            return VoidRetroactiveAttendanceResult.Failure(
                "Attendance.VoidReasonRequired",
                "Debe indicar el motivo de anulacion.");
        }

        string motivo = command.MotivoAnulacion.Trim();

        if (motivo.Length > 500)
        {
            return VoidRetroactiveAttendanceResult.Failure(
                "Attendance.VoidReasonInvalid",
                "El motivo no puede superar 500 caracteres.");
        }

        if (command.ActorUserId == Guid.Empty)
        {
            return VoidRetroactiveAttendanceResult.Failure(
                "Actor.Invalid",
                "No se pudo identificar al usuario.");
        }

        if (command.ActorRole != ApplicationRoles.Administrator)
        {
            return VoidRetroactiveAttendanceResult.Failure(
                "Actor.RoleForbidden",
                "La operacion requiere rol Administrador.");
        }

        string connectionString =
            _dbContext.Database.GetConnectionString()
            ?? throw new InvalidOperationException(
                "No existe la cadena SQL Server.");

        try
        {
            await using var connection =
                new SqlConnection(connectionString);

            await connection.OpenAsync(cancellationToken);

            await using var sqlCommand =
                new SqlCommand(
                    "dbo.SP_AnularRegistroAsistenciaRetroactiva",
                    connection)
                {
                    CommandType = CommandType.StoredProcedure
                };

            sqlCommand.Parameters.Add(
                "@SolicitudId",
                SqlDbType.BigInt
            ).Value = command.SolicitudId;

            sqlCommand.Parameters.Add(
                "@ActorUserId",
                SqlDbType.UniqueIdentifier
            ).Value = command.ActorUserId;

            sqlCommand.Parameters.Add(
                "@ActorUserName",
                SqlDbType.NVarChar,
                256
            ).Value = command.ActorUserName;

            sqlCommand.Parameters.Add(
                "@ActorRole",
                SqlDbType.NVarChar,
                100
            ).Value = command.ActorRole;

            sqlCommand.Parameters.Add(
                "@MotivoAnulacion",
                SqlDbType.NVarChar,
                500
            ).Value = motivo;

            sqlCommand.Parameters.Add(
                "@CorrelationId",
                SqlDbType.VarChar,
                100
            ).Value = command.CorrelationId;

            await using var reader =
                await sqlCommand.ExecuteReaderAsync(
                    cancellationToken);

            if (!await reader.ReadAsync(cancellationToken))
            {
                throw new InvalidOperationException(
                    "El procedimiento de anulacion no devolvio resultado.");
            }

            var resultado =
                new VoidedRetroactiveAttendanceReadModel(
                    reader.GetInt64(0),
                    reader.GetString(1),
                    reader.GetInt64(2),
                    reader.GetString(3),
                    DateTime.SpecifyKind(
                        reader.GetDateTime(4),
                        DateTimeKind.Utc),
                    reader.GetString(5));

            return VoidRetroactiveAttendanceResult.Success(
                resultado);
        }
        catch (SqlException ex) when (
            ex.Number >= 51800 &&
            ex.Number <= 51807)
        {
            return ex.Number switch
            {
                51800 => VoidRetroactiveAttendanceResult.Failure(
                    "Attendance.VoidRequestInvalid",
                    "La solicitud indicada no es valida."),

                51801 => VoidRetroactiveAttendanceResult.Failure(
                    "Attendance.VoidReasonRequired",
                    "El motivo de anulacion es obligatorio."),

                51802 or 51803 =>
                    VoidRetroactiveAttendanceResult.Failure(
                        "Actor.RoleForbidden",
                        "El usuario no tiene autorizacion administrativa."),

                51804 => VoidRetroactiveAttendanceResult.Failure(
                    "Attendance.VoidRequestNotFound",
                    "La solicitud no existe."),

                51805 => VoidRetroactiveAttendanceResult.Failure(
                    "Attendance.VoidRequestNotPending",
                    "Solo pueden anularse solicitudes pendientes."),

                51806 => VoidRetroactiveAttendanceResult.Failure(
                    "Attendance.VoidOfficialExists",
                    "Existen asistencias oficiales relacionadas."),

                _ => VoidRetroactiveAttendanceResult.Failure(
                    "Attendance.VoidConflict",
                    "No fue posible completar la anulacion.")
            };
        }
    }
}