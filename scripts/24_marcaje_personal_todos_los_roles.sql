-- Ejecutar como un solo bloque, conectado a transaccional_db.
IF DB_NAME() <> N'transaccional_db'
    THROW 51000, N'Seleccione la base de producción transaccional_db.', 1;

EXEC sys.sp_executesql N'ALTER PROCEDURE dbo.SP_GestionarAsistenciaPersonal
    @ActorUsuarioId uniqueidentifier,
    @ActorRol nvarchar(100),
    @Accion varchar(20),
    @CorrelationId varchar(100),
    @PersonalId bigint = NULL,
    @Fecha date = NULL,
    @Estado varchar(24) = NULL,
    @HoraEntrada time(0) = NULL,
    @Observacion nvarchar(500) = NULL,
    @Motivo nvarchar(500) = NULL,
    @Version binary(8) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @Ahora datetime2(3) = SYSUTCDATETIME();
    DECLARE @Local datetime2(3) = DATEADD(hour, -6, @Ahora);
    DECLARE @Hoy date = CONVERT(date, @Local);
    DECLARE @ActorNombre nvarchar(256), @Titular uniqueidentifier;
    DECLARE @EsDocente bit, @Cargo varchar(30), @Id bigint, @VersionActual binary(8);
    DECLARE @Antes nvarchar(max), @Despues nvarchar(max), @Evento nvarchar(150);
    DECLARE @ConfirmadoPor uniqueidentifier;

    IF @Accion IS NULL OR @Accion NOT IN (''MARCAR_ENTRADA'', ''REGISTRAR'', ''AUTORIZAR'', ''CORREGIR'')
    BEGIN
        ;THROW 56001, N''Acción inválida.'', 1;
    END;
    IF NULLIF(TRIM(@CorrelationId), '''') IS NULL
    BEGIN
        ;THROW 56002, N''Se requiere un identificador de correlación.'', 1;
    END;

    BEGIN TRY
        BEGIN TRANSACTION;

        SELECT @ActorNombre = u.UserName
        FROM dbo.Usuarios AS u WITH (HOLDLOCK)
        JOIN dbo.UsuarioRoles AS ur WITH (HOLDLOCK) ON ur.UserId = u.Id
        JOIN dbo.Roles AS r WITH (HOLDLOCK) ON r.Id = ur.RoleId
        WHERE u.Id = @ActorUsuarioId AND u.Activo = 1 AND r.Name = @ActorRol;

        IF @ActorNombre IS NULL
        BEGIN
            ;THROW 56003, N''Actor o rol no autorizado.'', 1;
        END;

        IF @Accion = ''MARCAR_ENTRADA''
        BEGIN
            IF @ActorRol NOT IN (N''Maestro'', N''Secretaria'', N''Director'', N''Administrador'')
            BEGIN
                ;THROW 56003, N''El rol no puede marcar su propia entrada.'', 1;
            END;

            SET @PersonalId = NULL;
            SELECT @PersonalId = pi.PersonalId
            FROM dbo.PersonalInstitucional AS pi WITH (HOLDLOCK)
            WHERE pi.UsuarioId = @ActorUsuarioId;

            SET @Fecha = @Hoy;
            SET @Estado = CASE
                WHEN TIMEFROMPARTS(DATEPART(hour, @Local), DATEPART(minute, @Local),
                                   DATEPART(second, @Local), 0, 0) <= CAST(''07:00:00'' AS time(0))
                THEN ''PRESENTE'' ELSE ''TARDANZA'' END;
            SET @HoraEntrada = TIMEFROMPARTS(DATEPART(hour, @Local), DATEPART(minute, @Local), DATEPART(second, @Local), 0, 0);
            SET @Observacion = NULL;
        END;

        IF @Fecha IS NULL OR @Fecha > @Hoy
        BEGIN
            ;THROW 56004, N''Indique una fecha válida y no futura.'', 1;
        END;

        SELECT @Titular = pi.UsuarioId,
               @EsDocente = CASE WHEN d.PersonalId IS NULL THEN 0 ELSE 1 END,
               @Cargo = c.Codigo
        FROM dbo.PersonalInstitucional AS pi WITH (HOLDLOCK)
        JOIN dbo.Cargo AS c WITH (HOLDLOCK) ON c.CargoId = pi.CargoId
        LEFT JOIN dbo.Docente AS d WITH (HOLDLOCK) ON d.PersonalId = pi.PersonalId
        WHERE pi.PersonalId = @PersonalId
          AND @Fecha >= pi.FechaIngreso
          AND (pi.FechaEgreso IS NULL OR @Fecha <= pi.FechaEgreso)
          AND (@Accion <> ''MARCAR_ENTRADA'' OR (pi.Activo = 1 AND c.Activo = 1));

        IF @Titular IS NULL
        BEGIN
            ;THROW 56005, N''El personal carece de una ficha válida para la fecha.'', 1;
        END;

        IF NOT (
            (@Accion = ''MARCAR_ENTRADA'' AND @Titular = @ActorUsuarioId)
            OR (@Accion = ''REGISTRAR'' AND @EsDocente = 0 AND @Cargo <> ''DOCENTE'' AND @ActorRol = N''Administrador'')
            OR (@Accion = ''AUTORIZAR'' AND @EsDocente = 1 AND @ActorRol IN (N''Secretaria'', N''Director'', N''Administrador''))
            OR (@Accion = ''CORREGIR'' AND (
                (@EsDocente = 1 AND @ActorRol IN (N''Secretaria'', N''Director'', N''Administrador''))
                OR (@EsDocente = 0 AND @Cargo <> ''DOCENTE'' AND @ActorRol = N''Administrador'')
            ))
        )
        BEGIN
            ;THROW 56003, N''El rol no puede realizar la acción sobre este personal.'', 1;
        END;

        IF @Accion IN (''MARCAR_ENTRADA'', ''REGISTRAR'', ''CORREGIR'')
           AND (@Estado IS NULL OR @Estado NOT IN (''PRESENTE'', ''AUSENTE'', ''TARDANZA'', ''PERMISO'')
                OR (@Estado IN (''PRESENTE'', ''TARDANZA'') AND @HoraEntrada IS NULL)
                OR (@Estado IN (''AUSENTE'', ''PERMISO'') AND @HoraEntrada IS NOT NULL))
        BEGIN
            ;THROW 56006, N''El estado y la hora de entrada son incompatibles.'', 1;
        END;

        SELECT @Id = AsistenciaPersonalId, @VersionActual = Version,
               @ConfirmadoPor = ConfirmadoPorUsuarioId
        FROM dbo.AsistenciaPersonal WITH (UPDLOCK, HOLDLOCK)
        WHERE PersonalId = @PersonalId AND Fecha = @Fecha;

        IF @Accion = ''MARCAR_ENTRADA'' AND @Id IS NOT NULL
        BEGIN
            SET @Despues = (
                SELECT AsistenciaPersonalId, PersonalId, Fecha, Estado, HoraEntrada, Observacion,
                       ConfirmadoPorUsuarioId, ConfirmadoEnUtc
                FROM dbo.AsistenciaPersonal WHERE AsistenciaPersonalId = @Id
                FOR JSON PATH, INCLUDE_NULL_VALUES, WITHOUT_ARRAY_WRAPPER
            );
            COMMIT;
            SELECT @Id AS AsistenciaPersonalId, @VersionActual AS Version, @Despues AS RegistroJson;
            RETURN;
        END;

        IF @Accion IN (''MARCAR_ENTRADA'', ''REGISTRAR'')
        BEGIN
            IF @Id IS NOT NULL
            BEGIN
                ;THROW 56007, N''Ya existe un registro para esa fecha.'', 1;
            END;

            INSERT dbo.AsistenciaPersonal
                (PersonalId, Fecha, Estado, HoraEntrada, Observacion, RegistradoPorUsuarioId, RegistradoEnUtc)
            VALUES (@PersonalId, @Fecha, @Estado, @HoraEntrada, @Observacion, @ActorUsuarioId, @Ahora);

            SET @Id = CONVERT(bigint, SCOPE_IDENTITY());
            SET @Evento = CASE WHEN @Accion = ''MARCAR_ENTRADA''
                AND @EsDocente = 1 THEN N''EntradaDocenteRegistrada''
                WHEN @Accion = ''MARCAR_ENTRADA'' THEN N''EntradaPersonalRegistrada''
                ELSE N''AsistenciaPersonalRegistrada'' END;
        END
        ELSE
        BEGIN
            IF @Id IS NULL
            BEGIN
                ;THROW 56008, N''No existe el registro solicitado.'', 1;
            END;
            IF @Version IS NULL OR @Version <> @VersionActual
            BEGIN
                ;THROW 56009, N''El registro cambió. Vuelva a cargar los datos.'', 1;
            END;
            IF @Accion = ''AUTORIZAR'' AND @ConfirmadoPor IS NOT NULL
            BEGIN
                ;THROW 56010, N''El registro ya está autorizado.'', 1;
            END;
            IF @Accion = ''CORREGIR'' AND NULLIF(TRIM(@Motivo), N'''') IS NULL
            BEGIN
                ;THROW 56011, N''Indique el motivo de la corrección.'', 1;
            END;

            SET @Antes = (
                SELECT Estado, HoraEntrada, Observacion, ConfirmadoPorUsuarioId, ConfirmadoEnUtc
                FROM dbo.AsistenciaPersonal WHERE AsistenciaPersonalId = @Id
                FOR JSON PATH, INCLUDE_NULL_VALUES, WITHOUT_ARRAY_WRAPPER
            );

            IF @Accion = ''AUTORIZAR''
            BEGIN
                UPDATE dbo.AsistenciaPersonal
                SET ConfirmadoPorUsuarioId = @ActorUsuarioId, ConfirmadoEnUtc = @Ahora
                WHERE AsistenciaPersonalId = @Id;
                SET @Evento = N''AsistenciaDocenteAutorizada'';
            END
            ELSE
            BEGIN
                UPDATE dbo.AsistenciaPersonal
                SET Estado = @Estado, HoraEntrada = @HoraEntrada, Observacion = @Observacion
                WHERE AsistenciaPersonalId = @Id;
                SET @Evento = N''AsistenciaPersonalCorregida'';
            END;
        END;

        SET @Despues = (
            SELECT AsistenciaPersonalId, PersonalId, Fecha, Estado, HoraEntrada, Observacion,
                   ConfirmadoPorUsuarioId, ConfirmadoEnUtc
            FROM dbo.AsistenciaPersonal WHERE AsistenciaPersonalId = @Id
            FOR JSON PATH, INCLUDE_NULL_VALUES, WITHOUT_ARRAY_WRAPPER
        );

        IF @Accion = ''CORREGIR''
        BEGIN
            INSERT dbo.HistorialAsistenciaPersonal
                (AsistenciaPersonalId, ActorUsuarioId, Motivo, AntesJson, DespuesJson, FechaUtc)
            VALUES (@Id, @ActorUsuarioId, TRIM(@Motivo), @Antes, @Despues, @Ahora);
        END;

        INSERT dbo.AuditoriaOutbox
            (Id, EventType, AggregateType, AggregateId, ActorUserId, ActorUserName, ActorRole,
             BeforeJson, AfterJson, WasSuccessful, CorrelationId, OccurredAtUtc, AttemptCount)
        VALUES
            (NEWID(), @Evento, N''AsistenciaPersonal'', CONVERT(nvarchar(100), @Id),
             @ActorUsuarioId, @ActorNombre, @ActorRol, @Antes, @Despues, 1, @CorrelationId,
             TODATETIMEOFFSET(@Ahora, ''+00:00''), 0);

        SELECT @VersionActual = Version FROM dbo.AsistenciaPersonal WHERE AsistenciaPersonalId = @Id;
        COMMIT;

        SELECT @Id AS AsistenciaPersonalId, @VersionActual AS Version, @Despues AS RegistroJson;
    END TRY
    BEGIN CATCH
        IF XACT_STATE() <> 0 ROLLBACK;
        THROW;
    END CATCH;
END;';