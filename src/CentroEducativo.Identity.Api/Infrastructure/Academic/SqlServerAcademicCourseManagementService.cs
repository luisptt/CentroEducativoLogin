using System.Data;
using CentroEducativo.Identity.Api.Application.Abstractions.Academic;
using CentroEducativo.Identity.Api.Application.Abstractions.Auditing;
using CentroEducativo.Identity.Api.Application.Academic;
using CentroEducativo.Identity.Api.Application.Auditing;
using CentroEducativo.Identity.Api.Domain.Constants;
using CentroEducativo.Identity.Api.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace CentroEducativo.Identity.Api.Infrastructure.Academic;

public sealed class SqlServerAcademicCourseManagementService
    : IAcademicCourseManagementService
{
    private readonly ApplicationDbContext _dbContext;
    private readonly IAuditOutboxService _auditOutboxService;

    public SqlServerAcademicCourseManagementService(
        ApplicationDbContext dbContext,
        IAuditOutboxService auditOutboxService)
    {
        _dbContext = dbContext;
        _auditOutboxService = auditOutboxService;
    }

    public async Task<AcademicCourseCatalog?> GetCatalogAsync(
        long groupId,
        CancellationToken cancellationToken = default)
    {
        if (groupId <= 0)
        {
            return null;
        }

        var connectionString =
            _dbContext.Database.GetConnectionString()
            ?? throw new InvalidOperationException(
                "No se encontro la conexion SQL.");

        await using var connection =
            new SqlConnection(connectionString);

        await connection.OpenAsync(cancellationToken);

        const string groupSql = """
            SELECT
                gsc.GradoId,
                g.Nombre
            FROM dbo.GradoSeccionCiclo AS gsc
            INNER JOIN dbo.Grado AS g
                ON g.GradoId = gsc.GradoId
            WHERE
                gsc.GradoSeccionCicloId = @GroupId
                AND gsc.Activo = 1
                AND g.Activo = 1;
            """;

        short gradeId;
        string gradeName;

        await using (var groupCommand =
            new SqlCommand(groupSql, connection))
        {
            groupCommand.Parameters.Add(
                "@GroupId",
                SqlDbType.BigInt
            ).Value = groupId;

            await using var reader =
                await groupCommand.ExecuteReaderAsync(
                    cancellationToken);

            if (!await reader.ReadAsync(cancellationToken))
            {
                return null;
            }

            gradeId = reader.GetInt16(0);
            gradeName = reader.GetString(1);
        }

        const string coursesSql = """
            SELECT
                c.CursoId,
                c.Codigo,
                c.Nombre,
                CAST(
                    CASE
                        WHEN o.OfertaCursoId IS NULL
                            THEN 0
                        ELSE 1
                    END AS bit
                ) AS YaAsignado,
                CAST(
                    ISNULL(o.Activo, 0)
                    AS bit
                ) AS OfertaActiva,
                o.PeriodosSemanalesEsperados
            FROM dbo.Curso AS c
            LEFT JOIN dbo.OfertaCurso AS o
                ON o.CursoId = c.CursoId
                AND o.GradoSeccionCicloId = @GroupId
            WHERE
                c.GradoId = @GradeId
                AND c.Activo = 1
            ORDER BY c.Nombre;
            """;

        var courses = new List<AcademicCourseCatalogItem>();

        await using (var coursesCommand =
            new SqlCommand(coursesSql, connection))
        {
            coursesCommand.Parameters.Add(
                "@GroupId",
                SqlDbType.BigInt
            ).Value = groupId;

            coursesCommand.Parameters.Add(
                "@GradeId",
                SqlDbType.SmallInt
            ).Value = gradeId;

            await using var reader =
                await coursesCommand.ExecuteReaderAsync(
                    cancellationToken);

            while (await reader.ReadAsync(cancellationToken))
            {
                courses.Add(new AcademicCourseCatalogItem(
                    reader.GetInt16(0),
                    reader.GetString(1),
                    reader.GetString(2),
                    reader.GetBoolean(3),
                    reader.GetBoolean(4),
                    reader.IsDBNull(5)
                        ? null
                        : reader.GetByte(5)));
            }
        }

        return new AcademicCourseCatalog(
            groupId,
            gradeId,
            gradeName,
            courses);
    }

    public Task<AcademicCourseOfferResult> AssignExistingAsync(
        long groupId,
        short courseId,
        byte periods,
        Guid actorUserId,
        CancellationToken cancellationToken = default)
    {
        return SaveAsync(
            groupId,
            courseId,
            null,
            null,
            periods,
            actorUserId,
            cancellationToken);
    }

    public Task<AcademicCourseOfferResult> CreateAndAssignAsync(
        long groupId,
        string code,
        string name,
        byte periods,
        Guid actorUserId,
        CancellationToken cancellationToken = default)
    {
        return SaveAsync(
            groupId,
            null,
            code,
            name,
            periods,
            actorUserId,
            cancellationToken);
    }

    private async Task<AcademicCourseOfferResult> SaveAsync(
        long groupId,
        short? existingCourseId,
        string? code,
        string? name,
        byte periods,
        Guid actorUserId,
        CancellationToken cancellationToken)
    {
        if (groupId <= 0 || actorUserId == Guid.Empty)
        {
            return AcademicCourseOfferResult.Failure(
                "Course.InvalidRequest",
                "El grupo o usuario no es valido.");
        }

        if (periods < 1 || periods > 40)
        {
            return AcademicCourseOfferResult.Failure(
                "Course.InvalidPeriods",
                "Los periodos semanales deben estar entre 1 y 40.");
        }

        bool createNew = !existingCourseId.HasValue;

        if (!createNew && existingCourseId!.Value <= 0)
        {
            return AcademicCourseOfferResult.Failure(
                "Course.InvalidCourse",
                "Selecciona un curso valido.");
        }

        code = code?.Trim().ToUpperInvariant();
        name = name?.Trim();

        if (createNew)
        {
            if (
                string.IsNullOrWhiteSpace(code) ||
                code.Length > 30 ||
                string.IsNullOrWhiteSpace(name) ||
                name.Length > 120
            )
            {
                return AcademicCourseOfferResult.Failure(
                    "Course.InvalidCatalogData",
                    "El codigo debe tener entre 1 y 30 caracteres " +
                    "y el nombre entre 1 y 120.");
            }

            if (!System.Text.RegularExpressions.Regex.IsMatch(
                code,
                @"^[A-Z0-9][A-Z0-9._-]*$"))
            {
                return AcademicCourseOfferResult.Failure(
                    "Course.InvalidCode",
                    "El codigo solo admite letras, numeros, " +
                    "puntos, guiones y guiones bajos.");
            }
        }

        var strategy =
            _dbContext.Database.CreateExecutionStrategy();

        return await strategy.ExecuteAsync(async () =>
        {
            _dbContext.ChangeTracker.Clear();

            await using var transaction =
                await _dbContext.Database.BeginTransactionAsync(
                    IsolationLevel.Serializable,
                    cancellationToken);

            try
            {
                var connection =
                    (SqlConnection)
                    _dbContext.Database.GetDbConnection();

                var sqlTransaction =
                    (SqlTransaction)
                    transaction.GetDbTransaction();

                const string groupSql = """
                    SELECT gsc.GradoId
                    FROM dbo.GradoSeccionCiclo AS gsc
                    INNER JOIN dbo.Grado AS g
                        ON g.GradoId = gsc.GradoId
                    WHERE
                        gsc.GradoSeccionCicloId = @GroupId
                        AND gsc.Activo = 1
                        AND g.Activo = 1;
                    """;

                short gradeId;

                await using (var groupCommand =
                    new SqlCommand(
                        groupSql,
                        connection,
                        sqlTransaction))
                {
                    groupCommand.Parameters.Add(
                        "@GroupId",
                        SqlDbType.BigInt
                    ).Value = groupId;

                    var result =
                        await groupCommand.ExecuteScalarAsync(
                            cancellationToken);

                    if (result is null || result is DBNull)
                    {
                        await transaction.RollbackAsync(
                            cancellationToken);

                        return AcademicCourseOfferResult.Failure(
                            "Group.NotFound",
                            "La clase no existe o no esta activa.");
                    }

                    gradeId = Convert.ToInt16(result);
                }

                short courseId;
                string courseCode;
                string courseName;

                if (createNew)
                {
                    const string duplicateSql = """
                        SELECT COUNT_BIG(*)
                        FROM dbo.Curso WITH (UPDLOCK, HOLDLOCK)
                        WHERE Codigo = @Code
                           OR (
                                GradoId = @GradeId
                                AND Nombre = @Name
                           );
                        """;

                    await using (var duplicateCommand =
                        new SqlCommand(
                            duplicateSql,
                            connection,
                            sqlTransaction))
                    {
                        duplicateCommand.Parameters.Add(
                            "@Code",
                            SqlDbType.VarChar,
                            30
                        ).Value = code!;

                        duplicateCommand.Parameters.Add(
                            "@Name",
                            SqlDbType.NVarChar,
                            120
                        ).Value = name!;

                        duplicateCommand.Parameters.Add(
                            "@GradeId",
                            SqlDbType.SmallInt
                        ).Value = gradeId;

                        var count = Convert.ToInt64(
                            await duplicateCommand.ExecuteScalarAsync(
                                cancellationToken));

                        if (count > 0)
                        {
                            await transaction.RollbackAsync(
                                cancellationToken);

                            return AcademicCourseOfferResult.Failure(
                                "Course.AlreadyExists",
                                "El codigo ya existe o el grado " +
                                "ya tiene un curso con ese nombre.");
                        }
                    }

                    const string insertCourseSql = """
                        INSERT INTO dbo.Curso
                        (
                            GradoId,
                            Codigo,
                            Nombre,
                            Activo
                        )
                        OUTPUT INSERTED.CursoId
                        VALUES
                        (
                            @GradeId,
                            @Code,
                            @Name,
                            1
                        );
                        """;

                    await using (var insertCourseCommand =
                        new SqlCommand(
                            insertCourseSql,
                            connection,
                            sqlTransaction))
                    {
                        insertCourseCommand.Parameters.Add(
                            "@GradeId",
                            SqlDbType.SmallInt
                        ).Value = gradeId;

                        insertCourseCommand.Parameters.Add(
                            "@Code",
                            SqlDbType.VarChar,
                            30
                        ).Value = code!;

                        insertCourseCommand.Parameters.Add(
                            "@Name",
                            SqlDbType.NVarChar,
                            120
                        ).Value = name!;

                        courseId = Convert.ToInt16(
                            await insertCourseCommand.ExecuteScalarAsync(
                                cancellationToken));
                    }

                    courseCode = code!;
                    courseName = name!;

                    _auditOutboxService.Enqueue(
                        new AuditEvent(
                            EventType: "CursoCreado",
                            AggregateType: "Curso",
                            AggregateId: courseId.ToString(),
                            WasSuccessful: true,
                            Before: null,
                            After: new
                            {
                                CursoId = courseId,
                                GradoId = gradeId,
                                Codigo = courseCode,
                                Nombre = courseName,
                                Activo = true
                            },
                            ActorUserId: actorUserId,
                            ActorRole: ApplicationRoles.Director));
                }
                else
                {
                    courseId = existingCourseId!.Value;

                    const string existingCourseSql = """
                        SELECT Codigo, Nombre
                        FROM dbo.Curso
                        WHERE
                            CursoId = @CourseId
                            AND GradoId = @GradeId
                            AND Activo = 1;
                        """;

                    await using var courseCommand =
                        new SqlCommand(
                            existingCourseSql,
                            connection,
                            sqlTransaction);

                    courseCommand.Parameters.Add(
                        "@CourseId",
                        SqlDbType.SmallInt
                    ).Value = courseId;

                    courseCommand.Parameters.Add(
                        "@GradeId",
                        SqlDbType.SmallInt
                    ).Value = gradeId;

                    await using var reader =
                        await courseCommand.ExecuteReaderAsync(
                            cancellationToken);

                    if (!await reader.ReadAsync(cancellationToken))
                    {
                        await reader.DisposeAsync();

                        await transaction.RollbackAsync(
                            cancellationToken);

                        return AcademicCourseOfferResult.Failure(
                            "Course.NotFound",
                            "El curso no existe, no esta activo " +
                            "o pertenece a otro grado.");
                    }

                    courseCode = reader.GetString(0);
                    courseName = reader.GetString(1);
                }

                const string duplicateOfferSql = """
                    SELECT COUNT_BIG(*)
                    FROM dbo.OfertaCurso
                        WITH (UPDLOCK, HOLDLOCK)
                    WHERE
                        GradoSeccionCicloId = @GroupId
                        AND CursoId = @CourseId;
                    """;

                await using (var duplicateOfferCommand =
                    new SqlCommand(
                        duplicateOfferSql,
                        connection,
                        sqlTransaction))
                {
                    duplicateOfferCommand.Parameters.Add(
                        "@GroupId",
                        SqlDbType.BigInt
                    ).Value = groupId;

                    duplicateOfferCommand.Parameters.Add(
                        "@CourseId",
                        SqlDbType.SmallInt
                    ).Value = courseId;

                    var count = Convert.ToInt64(
                        await duplicateOfferCommand.ExecuteScalarAsync(
                            cancellationToken));

                    if (count > 0)
                    {
                        await transaction.RollbackAsync(
                            cancellationToken);

                        return AcademicCourseOfferResult.Failure(
                            "Offer.AlreadyExists",
                            "El curso ya esta asociado a esta clase.");
                    }
                }

                const string insertOfferSql = """
                    INSERT INTO dbo.OfertaCurso
                    (
                        GradoSeccionCicloId,
                        CursoId,
                        PeriodosSemanalesEsperados,
                        Activo
                    )
                    OUTPUT INSERTED.OfertaCursoId
                    VALUES
                    (
                        @GroupId,
                        @CourseId,
                        @Periods,
                        1
                    );
                    """;

                long offerId;

                await using (var insertOfferCommand =
                    new SqlCommand(
                        insertOfferSql,
                        connection,
                        sqlTransaction))
                {
                    insertOfferCommand.Parameters.Add(
                        "@GroupId",
                        SqlDbType.BigInt
                    ).Value = groupId;

                    insertOfferCommand.Parameters.Add(
                        "@CourseId",
                        SqlDbType.SmallInt
                    ).Value = courseId;

                    insertOfferCommand.Parameters.Add(
                        "@Periods",
                        SqlDbType.TinyInt
                    ).Value = periods;

                    offerId = Convert.ToInt64(
                        await insertOfferCommand.ExecuteScalarAsync(
                            cancellationToken));
                }

                var created = new AcademicCourseOfferCreated(
                    offerId,
                    groupId,
                    courseId,
                    courseCode,
                    courseName,
                    periods,
                    true);

                _auditOutboxService.Enqueue(
                    new AuditEvent(
                        EventType: "OfertaCursoCreada",
                        AggregateType: "OfertaCurso",
                        AggregateId: offerId.ToString(),
                        WasSuccessful: true,
                        Before: null,
                        After: created,
                        ActorUserId: actorUserId,
                        ActorRole: ApplicationRoles.Director));

                await _dbContext.SaveChangesAsync(
                    cancellationToken);

                await transaction.CommitAsync(
                    cancellationToken);

                return AcademicCourseOfferResult.Success(created);
            }
            catch (SqlException ex)
                when (ex.Number is 2601 or 2627)
            {
                await transaction.RollbackAsync(
                    CancellationToken.None);

                _dbContext.ChangeTracker.Clear();

                return AcademicCourseOfferResult.Failure(
                    "Course.Conflict",
                    "El curso o su asociacion ya existe.");
            }
            catch
            {
                try
                {
                    await transaction.RollbackAsync(
                        CancellationToken.None);
                }
                catch
                {
                    // Conservar la excepcion original.
                }

                _dbContext.ChangeTracker.Clear();
                throw;
            }
        });
    }
}