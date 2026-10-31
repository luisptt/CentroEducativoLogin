using System.Data;
using System.Globalization;
using System.Text.Json;
using CentroEducativo.Identity.Api.Application.Abstractions.Attendance;
using CentroEducativo.Identity.Api.Application.Attendance;
using CentroEducativo.Identity.Api.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace CentroEducativo.Identity.Api.Infrastructure.Attendance;

public sealed partial class SqlServerAttendanceWriteService
    : IAttendanceWriteService
{
    private readonly ApplicationDbContext _dbContext;

    public SqlServerAttendanceWriteService(
        ApplicationDbContext dbContext)
    {
        _dbContext = dbContext;
    }


    /* =====================================================
       F.1 - SOLICITUD RETROACTIVA
       ===================================================== */

    public async Task<CreateRetroactiveAttendanceResult>
        CreateRetroactiveRequestAsync(
            CreateRetroactiveAttendanceCommand command,
            CancellationToken cancellationToken = default)
    {
        if (command.GradoSeccionCicloId <= 0)
        {
            return CreateRetroactiveAttendanceResult.Failure(
                "Attendance.GroupInvalid",
                "El grupo académico no es válido.");
        }

        if (command.FechaAsistencia == DateOnly.MinValue)
        {
            return CreateRetroactiveAttendanceResult.Failure(
                "Attendance.DateInvalid",
                "La fecha de asistencia es obligatoria.");
        }

        if (string.IsNullOrWhiteSpace(
                command.Motivo))
        {
            return CreateRetroactiveAttendanceResult.Failure(
                "Attendance.ReasonRequired",
                "Debe indicar el motivo del registro retroactivo.");
        }

        if (command.Detalle.Count == 0)
        {
            return CreateRetroactiveAttendanceResult.Failure(
                "Attendance.DetailRequired",
                "Debe incluir al menos un estudiante.");
        }

        string? connectionString =
            _dbContext.Database.GetConnectionString();

        if (string.IsNullOrWhiteSpace(
                connectionString))
        {
            throw new InvalidOperationException(
                "No existe una cadena de conexión para SQL Server.");
        }

        string payload =
            JsonSerializer.Serialize(
                new
                {
                    gradoSeccionCicloId =
                        command.GradoSeccionCicloId,

                    fechaAsistencia =
                        command.FechaAsistencia.ToString(
                            "yyyy-MM-dd",
                            CultureInfo.InvariantCulture),

                    motivo =
                        command.Motivo,

                    detalle =
                        command.Detalle.Select(
                            item => new
                            {
                                inscripcionEstudianteId =
                                    item.InscripcionEstudianteId,

                                estado =
                                    item.Estado,

                                observacion =
                                    item.Observacion
                            })
                });

        try
        {
            await using var connection =
                new SqlConnection(
                    connectionString);

            await connection.OpenAsync(
                cancellationToken);

            await using var sqlCommand =
                new SqlCommand(
                    "dbo.SP_SolicitarRegistroAsistenciaRetroactiva",
                    connection)
                {
                    CommandType =
                        CommandType.StoredProcedure
                };

            sqlCommand.Parameters.Add(
                new SqlParameter(
                    "@Payload",
                    SqlDbType.NVarChar,
                    -1)
                {
                    Value = payload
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
                    "El procedimiento de solicitud "
                    + "retroactiva no devolvió un resultado.");
            }

            var created =
                new RetroactiveAttendanceRequestReadModel(
                    reader.GetInt64(0),
                    reader.GetInt64(1),
                    DateOnly.FromDateTime(
                        reader.GetDateTime(2)),
                    reader.GetString(3),
                    reader.GetInt32(4),
                    reader.GetString(5));

            return
                CreateRetroactiveAttendanceResult.Success(
                    created);
        }
        catch (SqlException exception)
            when (
                exception.Number >= 51300
                && exception.Number <= 51318)
        {
            return exception.Number switch
            {
                51300 =>
                    CreateRetroactiveAttendanceResult.Failure(
                        "Attendance.InvalidJson",
                        "El contenido enviado no es válido."),

                51301 =>
                    CreateRetroactiveAttendanceResult.Failure(
                        "Attendance.HeaderIncomplete",
                        "Los datos generales de la solicitud "
                        + "están incompletos."),

                51302 =>
                    CreateRetroactiveAttendanceResult.Failure(
                        "Attendance.DateNotPast",
                        "El registro retroactivo solo permite "
                        + "fechas anteriores a hoy."),

                51303 =>
                    CreateRetroactiveAttendanceResult.Failure(
                        "Attendance.DetailRequired",
                        "La solicitud debe incluir al menos "
                        + "un estudiante."),

                51304 =>
                    CreateRetroactiveAttendanceResult.Failure(
                        "Attendance.DetailIncomplete",
                        "Uno o más estudiantes contienen "
                        + "datos incompletos."),

                51305 =>
                    CreateRetroactiveAttendanceResult.Failure(
                        "Attendance.StateInvalid",
                        "Uno o más estados de asistencia "
                        + "no son válidos."),

                51306 =>
                    CreateRetroactiveAttendanceResult.Failure(
                        "Attendance.DuplicateStudent",
                        "El detalle contiene estudiantes duplicados."),

                51307 =>
                    CreateRetroactiveAttendanceResult.Failure(
                        "Actor.Invalid",
                        "No fue posible identificar "
                        + "al usuario autenticado."),

                51308 =>
                    CreateRetroactiveAttendanceResult.Failure(
                        "Actor.RoleForbidden",
                        "El usuario no posee el rol requerido "
                        + "para esta operación."),

                51309 =>
                    CreateRetroactiveAttendanceResult.Failure(
                        "Attendance.GroupNotFound",
                        "El grupo académico no existe "
                        + "o no está activo."),

                51310 =>
                    CreateRetroactiveAttendanceResult.Failure(
                        "Attendance.DateOutsideCycle",
                        "La fecha no pertenece al ciclo "
                        + "escolar del grupo."),

                51311 =>
                    CreateRetroactiveAttendanceResult.Failure(
                        "Attendance.ScheduleNotPublished",
                        "El grupo no posee un horario publicado "
                        + "vigente para la fecha."),

                51312 =>
                    CreateRetroactiveAttendanceResult.Failure(
                        "Attendance.TeacherNotAuthorized",
                        "El maestro no tiene una clase autorizada "
                        + "con el grupo en esa fecha."),

                51313 =>
                    CreateRetroactiveAttendanceResult.Failure(
                        "Attendance.StudentInvalid",
                        "Uno o más estudiantes no pertenecen "
                        + "activamente al grupo."),

                51314 =>
                    CreateRetroactiveAttendanceResult.Failure(
                        "Attendance.NoActiveStudents",
                        "El grupo no posee estudiantes activos."),

                51315 =>
                    CreateRetroactiveAttendanceResult.Failure(
                        "Attendance.IncompleteRoster",
                        "La solicitud debe incluir a todos "
                        + "los estudiantes activos."),

                51316 =>
                    CreateRetroactiveAttendanceResult.Failure(
                        "Attendance.RosterMismatch",
                        "El detalle no coincide exactamente "
                        + "con los estudiantes activos."),

                51317 =>
                    CreateRetroactiveAttendanceResult.Failure(
                        "Attendance.OfficialExists",
                        "Ya existe asistencia oficial para "
                        + "el grupo en esa fecha."),

                51318 =>
                    CreateRetroactiveAttendanceResult.Failure(
                        "Attendance.PendingRequestExists",
                        "Ya existe una solicitud retroactiva "
                        + "pendiente para el grupo y la fecha."),

                _ =>
                    CreateRetroactiveAttendanceResult.Failure(
                        "Attendance.CreateFailed",
                        "No fue posible crear la solicitud "
                        + "retroactiva.")
            };
        }
    }


    /* =====================================================
       F.2 - APROBACIÓN POR SECRETARÍA
       ===================================================== */

    public async Task<ApproveRetroactiveAttendanceResult>
        ApproveRetroactiveRequestAsync(
            ApproveRetroactiveAttendanceCommand command,
            CancellationToken cancellationToken = default)
    {
        if (command.SolicitudId <= 0)
        {
            return ApproveRetroactiveAttendanceResult.Failure(
                "Attendance.RequestInvalid",
                "La solicitud indicada no es válida.");
        }

        string? connectionString =
            _dbContext.Database.GetConnectionString();

        if (string.IsNullOrWhiteSpace(
                connectionString))
        {
            throw new InvalidOperationException(
                "No existe una cadena de conexión para SQL Server.");
        }

        try
        {
            await using var connection =
                new SqlConnection(
                    connectionString);

            await connection.OpenAsync(
                cancellationToken);

            await using (
                var sqlCommand =
                    new SqlCommand(
                        "dbo.SP_AprobarRegistroAsistenciaRetroactiva",
                        connection)
                    {
                        CommandType =
                            CommandType.StoredProcedure
                    })
            {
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

                await sqlCommand.ExecuteNonQueryAsync(
                    cancellationToken);
            }

            const string verificationSql = """
                SELECT
                    s.SolicitudRegistroAsistenciaRetroactivaId,
                    s.GradoSeccionCicloId,
                    s.FechaAsistencia,
                    s.EstadoSolicitud,
                    (
                        SELECT COUNT(*)
                        FROM dbo.AsistenciaEstudiante a
                        INNER JOIN dbo.InscripcionEstudiante i
                            ON i.InscripcionEstudianteId =
                               a.InscripcionEstudianteId
                        INNER JOIN dbo.GradoSeccionCiclo gsc
                            ON gsc.CicloEscolarId =
                               i.CicloEscolarId
                           AND gsc.GradoId =
                               i.GradoId
                           AND gsc.SeccionId =
                               i.SeccionId
                        WHERE
                            gsc.GradoSeccionCicloId =
                                s.GradoSeccionCicloId
                            AND a.Fecha =
                                s.FechaAsistencia
                    ) AS CantidadAsistenciasOficiales
                FROM dbo.SolicitudRegistroAsistenciaRetroactiva s
                WHERE
                    s.SolicitudRegistroAsistenciaRetroactivaId =
                        @SolicitudId;
                """;

            await using var verificationCommand =
                new SqlCommand(
                    verificationSql,
                    connection);

            verificationCommand.Parameters.Add(
                new SqlParameter(
                    "@SolicitudId",
                    SqlDbType.BigInt)
                {
                    Value =
                        command.SolicitudId
                });

            await using var reader =
                await verificationCommand.ExecuteReaderAsync(
                    cancellationToken);

            if (!await reader.ReadAsync(
                    cancellationToken))
            {
                return
                    ApproveRetroactiveAttendanceResult.Failure(
                        "Attendance.RequestNotFound",
                        "La solicitud retroactiva no existe.");
            }

            var approved =
                new ApprovedRetroactiveAttendanceReadModel(
                    reader.GetInt64(0),
                    reader.GetInt64(1),
                    DateOnly.FromDateTime(
                        reader.GetDateTime(2)),
                    reader.GetString(3),
                    reader.GetInt32(4),
                    command.CorrelationId);

            return
                ApproveRetroactiveAttendanceResult.Success(
                    approved);
        }
        catch (SqlException exception)
            when (
                exception.Number >= 51400
                && exception.Number < 51500)
        {
            if (exception.Number == 51403)
            {
                return
                    ApproveRetroactiveAttendanceResult.Failure(
                        "Actor.RoleForbidden",
                        "El usuario no posee autorización "
                        + "para aprobar la solicitud.");
            }

            return
                ApproveRetroactiveAttendanceResult.Failure(
                    "Attendance.ApprovalRejected",
                    "SQL Server rechazó la aprobación "
                    + "porque una regla de negocio "
                    + "no se cumplió.");
        }
    }
}
