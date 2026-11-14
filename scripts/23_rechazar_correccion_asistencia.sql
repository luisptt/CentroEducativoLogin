
USE transaccional_db;
GO

CREATE OR ALTER PROCEDURE
    dbo.SP_RechazarCorreccionAsistenciaEstudiante
(
    @SolicitudId bigint,

    @ActorUserId uniqueidentifier,

    @ActorUserName nvarchar(256),

    @ActorRole nvarchar(100),

    @ComentarioResolucion nvarchar(1000),

    @CorrelationId varchar(100) = NULL
)
AS
BEGIN

    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE
        @Fecha date,
        @AsistenciaEstudianteId bigint,

        @EstadoSolicitud varchar(12),

        @EstadoActual varchar(24),
        @ObservacionActual nvarchar(500),

        @EstadoSolicitado varchar(24),
        @ObservacionSolicitada nvarchar(500),

        @Motivo nvarchar(500),

        @SolicitadoPorUsuarioId uniqueidentifier,

        @ResueltoEnUtc datetime2(7),

        @BeforeJson nvarchar(max),
        @AfterJson nvarchar(max);


    -- =============================================
    -- 1. NORMALIZAR ENTRADAS
    -- =============================================

    SET @ActorUserName =
        NULLIF(
            LTRIM(RTRIM(@ActorUserName)),
            N''
        );

    SET @ActorRole =
        NULLIF(
            LTRIM(RTRIM(@ActorRole)),
            N''
        );

    SET @ComentarioResolucion =
        NULLIF(
            LTRIM(RTRIM(@ComentarioResolucion)),
            N''
        );

    SET @CorrelationId =
        NULLIF(
            LTRIM(RTRIM(@CorrelationId)),
            ''
        );

    IF @CorrelationId IS NULL
    BEGIN

        SET @CorrelationId =
            REPLACE(
                CONVERT(varchar(36), NEWID()),
                '-',
                ''
            );

    END;


    -- =============================================
    -- 2. VALIDAR ENTRADAS
    -- =============================================

    IF @SolicitudId IS NULL
       OR @SolicitudId <= 0
    BEGIN

        ;THROW 51700,
            'La solicitud de correccion indicada no es valida.',
            1;

    END;


    IF @ActorUserId IS NULL
       OR @ActorUserName IS NULL
       OR @ActorRole IS NULL
    BEGIN

        ;THROW 51701,
            'No fue posible identificar al usuario que rechaza la solicitud.',
            1;

    END;


    IF @ActorRole <> N'Secretaria'
    BEGIN

        ;THROW 51702,
            'Solo un usuario con rol Secretaria puede rechazar solicitudes.',
            1;

    END;


    IF NOT EXISTS
    (
        SELECT 1

        FROM dbo.Usuarios u

        INNER JOIN dbo.UsuarioRoles ur
            ON ur.UserId = u.Id

        INNER JOIN dbo.Roles r
            ON r.Id = ur.RoleId

        WHERE
            u.Id = @ActorUserId

            AND u.Activo = 1

            AND r.Name = N'Secretaria'
    )
    BEGIN

        ;THROW 51703,
            'El usuario autenticado no posee el rol Secretaria activo en el sistema.',
            1;

    END;


    IF @ComentarioResolucion IS NULL
    BEGIN

        ;THROW 51704,
            'Debe indicar el motivo por el cual se rechaza la solicitud.',
            1;

    END;


    -- Se mantiene el limite actual de 500 caracteres
    -- utilizado por los procedimientos y contratos existentes.

    IF LEN(@ComentarioResolucion) > 500
    BEGIN

        ;THROW 51705,
            'El motivo de rechazo no puede superar los 500 caracteres.',
            1;

    END;


    -- =============================================
    -- 3. TRANSACCION SERIALIZABLE
    -- =============================================

    SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;

    BEGIN TRY

        BEGIN TRAN;


        -- =========================================
        -- 3.1 LEER Y BLOQUEAR SOLICITUD
        -- =========================================

        SELECT
            @Fecha =
                s.Fecha,

            @AsistenciaEstudianteId =
                s.AsistenciaEstudianteId,

            @EstadoSolicitud =
                s.EstadoSolicitud,

            @EstadoActual =
                s.EstadoActual,

            @ObservacionActual =
                s.ObservacionActual,

            @EstadoSolicitado =
                s.EstadoSolicitado,

            @ObservacionSolicitada =
                s.ObservacionSolicitada,

            @Motivo =
                s.Motivo,

            @SolicitadoPorUsuarioId =
                s.SolicitadoPorUsuarioId

        FROM dbo.SolicitudCorreccionAsistenciaEstudiante s
        WITH
        (
            UPDLOCK,
            HOLDLOCK
        )

        WHERE
            s.SolicitudCorreccionAsistenciaEstudianteId =
                @SolicitudId;


        IF @EstadoSolicitud IS NULL
        BEGIN

            ;THROW 51706,
                'La solicitud de correccion no existe.',
                1;

        END;


        -- =========================================
        -- 3.2 VALIDAR ESTADO
        -- =========================================

        IF @EstadoSolicitud <> 'PENDIENTE'
        BEGIN

            ;THROW 51707,
                'La solicitud ya fue resuelta y no puede rechazarse nuevamente.',
                1;

        END;


        -- =========================================
        -- 4. GENERAR FECHA DE RESOLUCION
        -- =========================================

        SET @ResueltoEnUtc =
            SYSUTCDATETIME();


        -- =========================================
        -- 5. BEFORE JSON
        -- =========================================

        SET @BeforeJson =
        (
            SELECT
                @SolicitudId
                    AS SolicitudCorreccionAsistenciaEstudianteId,

                @Fecha
                    AS Fecha,

                @AsistenciaEstudianteId
                    AS AsistenciaEstudianteId,

                @EstadoSolicitud
                    AS EstadoSolicitud,

                @EstadoActual
                    AS EstadoActual,

                @ObservacionActual
                    AS ObservacionActual,

                @EstadoSolicitado
                    AS EstadoSolicitado,

                @ObservacionSolicitada
                    AS ObservacionSolicitada,

                @Motivo
                    AS Motivo,

                @SolicitadoPorUsuarioId
                    AS SolicitadoPorUsuarioId

            FOR JSON PATH,
                WITHOUT_ARRAY_WRAPPER
        );


        -- =========================================
        -- 6. RECHAZAR SOLICITUD
        -- =========================================

        UPDATE dbo.SolicitudCorreccionAsistenciaEstudiante

        SET
            EstadoSolicitud =
                'RECHAZADA',

            ResueltoPorUsuarioId =
                @ActorUserId,

            ResueltoEnUtc =
                @ResueltoEnUtc,

            ComentarioResolucion =
                @ComentarioResolucion

        WHERE
            SolicitudCorreccionAsistenciaEstudianteId =
                @SolicitudId

            AND EstadoSolicitud =
                'PENDIENTE';


        IF @@ROWCOUNT <> 1
        BEGIN

            ;THROW 51708,
                'No fue posible cambiar la solicitud a RECHAZADA.',
                1;

        END;


        -- =========================================
        -- 7. AFTER JSON
        -- =========================================

        SET @AfterJson =
        (
            SELECT
                @SolicitudId
                    AS SolicitudCorreccionAsistenciaEstudianteId,

                @Fecha
                    AS Fecha,

                @AsistenciaEstudianteId
                    AS AsistenciaEstudianteId,

                'RECHAZADA'
                    AS EstadoSolicitud,

                @ActorUserId
                    AS ResueltoPorUsuarioId,

                @ResueltoEnUtc
                    AS ResueltoEnUtc,

                @ComentarioResolucion
                    AS ComentarioResolucion

            FOR JSON PATH,
                WITHOUT_ARRAY_WRAPPER
        );


        -- =========================================
        -- 8. REGISTRAR AUDITORIA OUTBOX
        -- =========================================

        INSERT INTO dbo.AuditoriaOutbox
        (
            Id,
            EventType,
            AggregateType,
            AggregateId,

            ActorUserId,
            ActorUserName,
            ActorRole,

            BeforeJson,
            AfterJson,

            WasSuccessful,

            CorrelationId,

            OccurredAtUtc,

            AttemptCount
        )
        VALUES
        (
            NEWID(),

            N'SolicitudCorreccionAsistenciaRechazada',

            N'SolicitudCorreccionAsistenciaEstudiante',

            CONVERT(
                nvarchar(100),
                @SolicitudId
            ),

            @ActorUserId,
            @ActorUserName,
            @ActorRole,

            @BeforeJson,
            @AfterJson,

            1,

            @CorrelationId,

            TODATETIMEOFFSET(
                @ResueltoEnUtc,
                '+00:00'
            ),

            0
        );


        -- =========================================
        -- 9. CONFIRMAR TRANSACCION
        -- =========================================

        COMMIT;


        -- =========================================
        -- 10. DEVOLVER RESULTADO
        -- =========================================

        SELECT
            @SolicitudId
                AS SolicitudCorreccionAsistenciaEstudianteId,

            @AsistenciaEstudianteId
                AS AsistenciaEstudianteId,

            @Fecha
                AS Fecha,

            CAST(
                'RECHAZADA'
                AS varchar(12)
            )
                AS EstadoSolicitud,

            @ActorUserId
                AS ResueltoPorUsuarioId,

            @ResueltoEnUtc
                AS ResueltoEnUtc,

            @ComentarioResolucion
                AS ComentarioResolucion,

            @CorrelationId
                AS CorrelationId;


    END TRY

    BEGIN CATCH

        IF XACT_STATE() <> 0
        BEGIN

            ROLLBACK;

        END;

        THROW;

    END CATCH;

END;
GO


-- =============================================
-- 11. VERIFICAR CREACION
-- =============================================

SELECT
    name,
    type_desc,
    create_date,
    modify_date

FROM sys.objects

WHERE
    object_id = OBJECT_ID(
        'dbo.SP_RechazarCorreccionAsistenciaEstudiante'
    );

GO
