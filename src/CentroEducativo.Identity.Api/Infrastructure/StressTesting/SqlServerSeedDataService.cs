using System.Data;
using System.Diagnostics;
using CentroEducativo.Identity.Api.Application.StressTesting;
using Microsoft.Data.SqlClient;

namespace CentroEducativo.Identity.Api.Infrastructure.StressTesting;

public sealed class SqlServerSeedDataService : ISeedDataService
{
    private const int SyntheticStudentCount = 400;
    private const int ExpectedAttendanceRows = 50_000;
    private const string CuiPrefix = "990000000";
    private const string MineducPrefix = "STRESS-MIN-";

    private static readonly IReadOnlyDictionary<short, int>
        RequiredWeekdaysByYear =
            new Dictionary<short, int>
            {
                [2024] = 42,
                [2025] = 42,
                [2026] = 41
            };

    private static readonly IReadOnlyDictionary<short, int>
        ExpectedRowsByYear =
            new Dictionary<short, int>
            {
                [2024] = 16_800,
                [2025] = 16_800,
                [2026] = 16_400
            };

    private static readonly IReadOnlyDictionary<short, int>
        ExpectedPartitionByYear =
            new Dictionary<short, int>
            {
                [2024] = 2,
                [2025] = 3,
                [2026] = 4
            };

    private readonly string _connectionString;
    private readonly IHostEnvironment _environment;
    private readonly ILogger<SqlServerSeedDataService> _logger;

    public SqlServerSeedDataService(
        IConfiguration configuration,
        IHostEnvironment environment,
        ILogger<SqlServerSeedDataService> logger)
    {
        _connectionString =
            configuration.GetConnectionString("SqlServer")
            ?? throw new InvalidOperationException(
                "No se encontró la conexión SQL Server.");

        _environment = environment;
        _logger = logger;
    }

    public async Task<SeedDataResult> ExecuteAsync(
        Guid actorUserId,
        SeedExecutionMode mode,
        CancellationToken cancellationToken = default)
    {
        if (!_environment.IsDevelopment())
        {
            throw new InvalidOperationException(
                "El endpoint de stress test solo está habilitado "
                + "en el entorno Development.");
        }

        if (actorUserId == Guid.Empty)
        {
            throw new InvalidOperationException(
                "El identificador del usuario autenticado no es válido.");
        }

        var totalStopwatch = Stopwatch.StartNew();

        await using var connection =
            new SqlConnection(_connectionString);

        await connection.OpenAsync(cancellationToken);

        await ValidateDatabaseAsync(
            connection,
            actorUserId,
            cancellationToken);

        await using var transaction =
            (SqlTransaction)await connection.BeginTransactionAsync(
                IsolationLevel.ReadCommitted,
                cancellationToken);

        var transactionFinished = false;

        try
        {
            await AcquireStressTestLockAsync(
                connection,
                transaction,
                cancellationToken);

            var cycles =
                await EnsureCyclesAsync(
                    connection,
                    transaction,
                    cancellationToken);

            await EnsureHistoricalGradeSectionsAsync(
                connection,
                transaction,
                cycles[2024].Id,
                cycles[2025].Id,
                cycles[2026].Id,
                cancellationToken);

            var gradeSections =
                await ReadGradeSectionsAsync(
                    connection,
                    transaction,
                    cycles,
                    cancellationToken);

            var syntheticStudents =
                BuildSyntheticStudents();

            await BulkInsertPersonsAsync(
                connection,
                transaction,
                syntheticStudents,
                cancellationToken);

            var personaIds =
                await ReadSyntheticPersonaIdsAsync(
                    connection,
                    transaction,
                    cancellationToken);

            ValidateExactCount(
                personaIds.Count,
                SyntheticStudentCount,
                "personas sintéticas");

            await BulkInsertStudentsAsync(
                connection,
                transaction,
                syntheticStudents,
                personaIds,
                cancellationToken);

            var studentIds =
                await ReadSyntheticStudentIdsAsync(
                    connection,
                    transaction,
                    cancellationToken);

            ValidateExactCount(
                studentIds.Count,
                SyntheticStudentCount,
                "estudiantes sintéticos");

            await BulkInsertEnrollmentsAsync(
                connection,
                transaction,
                actorUserId,
                cycles,
                gradeSections,
                syntheticStudents,
                studentIds,
                cancellationToken);

            var enrollmentIds =
                await ReadSyntheticEnrollmentIdsAsync(
                    connection,
                    transaction,
                    cancellationToken);

            ValidateExactCount(
                enrollmentIds.Count,
                SyntheticStudentCount * 3,
                "inscripciones sintéticas");

            var attendanceTable =
                BuildAttendanceTable(
                    actorUserId,
                    cycles,
                    syntheticStudents,
                    enrollmentIds);

            ValidateExactCount(
                attendanceTable.Rows.Count,
                ExpectedAttendanceRows,
                "asistencias generadas en memoria");

            var bulkStopwatch = Stopwatch.StartNew();

            await BulkInsertAttendanceAsync(
                connection,
                transaction,
                attendanceTable,
                cancellationToken);

            bulkStopwatch.Stop();

            var yearResults =
                await ReadYearAndPartitionResultsAsync(
                    connection,
                    transaction,
                    cancellationToken);

            ValidateYearResults(yearResults);

            var stateResults =
                await ReadStateResultsAsync(
                    connection,
                    transaction,
                    cancellationToken);

            ValidateStateResults(stateResults);

            var totalInserted =
                yearResults.Sum(item => item.Rows);

            ValidateExactCount(
                totalInserted,
                ExpectedAttendanceRows,
                "asistencias persistidas dentro de la transacción");

            bool rolledBack;

            if (mode == SeedExecutionMode.Rollback)
            {
                await transaction.RollbackAsync(CancellationToken.None);
                rolledBack = true;
            }
            else
            {
                await transaction.CommitAsync(cancellationToken);
                rolledBack = false;
            }

            transactionFinished = true;

            var persisted =
                await ReadPersistedSyntheticCountsAsync(
                    connection,
                    cancellationToken);

            if (rolledBack
                && (
                    persisted.Persons != 0
                    || persisted.Students != 0
                    || persisted.Enrollments != 0
                    || persisted.Attendances != 0))
            {
                throw new InvalidOperationException(
                    "El ROLLBACK terminó, pero aún existen datos "
                    + "sintéticos persistidos.");
            }

            if (!rolledBack
                && (
                    persisted.Persons != SyntheticStudentCount
                    || persisted.Students != SyntheticStudentCount
                    || persisted.Enrollments != SyntheticStudentCount * 3
                    || persisted.Attendances != ExpectedAttendanceRows))
            {
                throw new InvalidOperationException(
                    "El COMMIT terminó, pero los conteos persistidos "
                    + "no coinciden con el stress test esperado.");
            }

            totalStopwatch.Stop();

            _logger.LogInformation(
                "Stress test completado. Mode={Mode}; "
                + "Attendances={Attendances}; BulkMs={BulkMs}; "
                + "TotalMs={TotalMs}; ActorUserId={ActorUserId}.",
                mode,
                ExpectedAttendanceRows,
                bulkStopwatch.ElapsedMilliseconds,
                totalStopwatch.ElapsedMilliseconds,
                actorUserId);

            return new SeedDataResult(
                Mode: mode.ToString(),
                SyntheticStudents: SyntheticStudentCount,
                SyntheticEnrollments: SyntheticStudentCount * 3,
                AttendanceRows: ExpectedAttendanceRows,
                TotalElapsedMilliseconds:
                    totalStopwatch.ElapsedMilliseconds,
                BulkCopyElapsedMilliseconds:
                    bulkStopwatch.ElapsedMilliseconds,
                RowsByYear: yearResults,
                RowsByState: stateResults,
                RolledBack: rolledBack,
                PersistedAfterExecution: persisted);
        }
        catch
        {
            if (!transactionFinished)
            {
                try
                {
                    await transaction.RollbackAsync(
                        CancellationToken.None);
                }
                catch (Exception rollbackException)
                {
                    _logger.LogError(
                        rollbackException,
                        "No fue posible confirmar el rollback "
                        + "del stress test.");
                }
            }

            throw;
        }
    }

    private static async Task AcquireStressTestLockAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        CancellationToken cancellationToken)
    {
        const string sql = """
            DECLARE @Result int;

            EXEC @Result = sys.sp_getapplock
                @Resource = N'CentroEducativo.StressTest.Asistencia',
                @LockMode = N'Exclusive',
                @LockOwner = N'Transaction',
                @LockTimeout = 0;

            SELECT @Result;
            """;

        await using var command =
            new SqlCommand(
                sql,
                connection,
                transaction);

        var result =
            Convert.ToInt32(
                await command.ExecuteScalarAsync(
                    cancellationToken));

        if (result < 0)
        {
            throw new InvalidOperationException(
                "Ya existe otra ejecución del stress test "
                + "en curso.");
        }
    }

    private static async Task ValidateDatabaseAsync(
        SqlConnection connection,
        Guid actorUserId,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT
                DB_NAME() AS DatabaseName,
                CASE WHEN EXISTS
                (
                    SELECT 1
                    FROM dbo.EsquemaAplicacionVersion
                    WHERE ScriptId = 'CE-NORM-005'
                ) THEN 1 ELSE 0 END AS HasNorm005,
                CASE WHEN EXISTS
                (
                    SELECT 1
                    FROM dbo.EsquemaAplicacionVersion
                    WHERE ScriptId = 'CE-NORM-006'
                ) THEN 1 ELSE 0 END AS HasNorm006,
                CASE WHEN EXISTS
                (
                    SELECT 1
                    FROM dbo.Usuarios
                    WHERE Id = @ActorUserId
                      AND Activo = 1
                ) THEN 1 ELSE 0 END AS HasActor,
                (
                    SELECT COUNT(*)
                    FROM dbo.Persona
                    WHERE CUI LIKE '990000000%'
                ) AS ExistingStressPersons;
            """;

        await using var command =
            new SqlCommand(sql, connection);

        command.Parameters.Add(
            new SqlParameter(
                "@ActorUserId",
                SqlDbType.UniqueIdentifier)
            {
                Value = actorUserId
            });

        await using var reader =
            await command.ExecuteReaderAsync(cancellationToken);

        if (!await reader.ReadAsync(cancellationToken))
        {
            throw new InvalidOperationException(
                "No fue posible validar la base de datos.");
        }

        var databaseName = reader.GetString(0);
        var hasNorm005 = reader.GetInt32(1) == 1;
        var hasNorm006 = reader.GetInt32(2) == 1;
        var hasActor = reader.GetInt32(3) == 1;
        var existingStressPersons = reader.GetInt32(4);

        if (!string.Equals(
                databaseName,
                "transaccional_db",
                StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                "El stress test debe ejecutarse únicamente "
                + "sobre transaccional_db.");
        }

        if (!hasNorm005 || !hasNorm006)
        {
            throw new InvalidOperationException(
                "CE-NORM-005 y CE-NORM-006 deben estar "
                + "aplicadas antes del stress test.");
        }

        if (!hasActor)
        {
            throw new InvalidOperationException(
                "El usuario autenticado no existe o está inactivo.");
        }

        if (existingStressPersons != 0)
        {
            throw new InvalidOperationException(
                "Ya existen datos sintéticos STRESS en la base. "
                + "Límpielos antes de iniciar una nueva ejecución.");
        }
    }

    private static async Task<Dictionary<short, CycleInfo>>
        EnsureCyclesAsync(
            SqlConnection connection,
            SqlTransaction transaction,
            CancellationToken cancellationToken)
    {
        const string insertSql = """
            IF NOT EXISTS
            (
                SELECT 1
                FROM dbo.CicloEscolar
                WHERE Anio = @Year
            )
            BEGIN
                INSERT dbo.CicloEscolar
                (
                    Anio,
                    FechaInicio,
                    FechaFin,
                    Activo
                )
                VALUES
                (
                    @Year,
                    @StartDate,
                    @EndDate,
                    0
                );
            END;
            """;

        var definitions =
            new[]
            {
                new CycleDefinition(
                    2024,
                    new DateTime(2024, 1, 8),
                    new DateTime(2024, 10, 11)),
                new CycleDefinition(
                    2025,
                    new DateTime(2025, 1, 8),
                    new DateTime(2025, 10, 10))
            };

        foreach (var definition in definitions)
        {
            await using var command =
                new SqlCommand(
                    insertSql,
                    connection,
                    transaction);

            command.Parameters.Add(
                new SqlParameter("@Year", SqlDbType.SmallInt)
                {
                    Value = definition.Year
                });

            command.Parameters.Add(
                new SqlParameter("@StartDate", SqlDbType.Date)
                {
                    Value = definition.StartDate
                });

            command.Parameters.Add(
                new SqlParameter("@EndDate", SqlDbType.Date)
                {
                    Value = definition.EndDate
                });

            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        const string readSql = """
            SELECT
                CicloEscolarId,
                Anio,
                FechaInicio,
                FechaFin
            FROM dbo.CicloEscolar
            WHERE Anio IN (2024, 2025, 2026)
            ORDER BY Anio;
            """;

        await using var readCommand =
            new SqlCommand(
                readSql,
                connection,
                transaction);

        await using var reader =
            await readCommand.ExecuteReaderAsync(
                cancellationToken);

        var cycles = new Dictionary<short, CycleInfo>();

        while (await reader.ReadAsync(cancellationToken))
        {
            var year = reader.GetInt16(1);

            cycles[year] =
                new CycleInfo(
                    Id: reader.GetInt16(0),
                    Year: year,
                    StartDate: reader.GetDateTime(2),
                    EndDate: reader.GetDateTime(3));
        }

        if (cycles.Count != 3)
        {
            throw new InvalidOperationException(
                "No están disponibles los ciclos 2024, 2025 y 2026.");
        }

        foreach (var year in RequiredWeekdaysByYear.Keys)
        {
            var generated =
                GenerateWeekdays(
                    cycles[year].StartDate,
                    RequiredWeekdaysByYear[year]);

            if (generated[^1] > cycles[year].EndDate)
            {
                throw new InvalidOperationException(
                    $"El ciclo {year} no contiene suficientes días "
                    + "hábiles para el stress test.");
            }
        }

        return cycles;
    }

    private static async Task EnsureHistoricalGradeSectionsAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        short cycle2024Id,
        short cycle2025Id,
        short cycle2026Id,
        CancellationToken cancellationToken)
    {
        const string sql = """
            INSERT dbo.GradoSeccionCiclo
            (
                CicloEscolarId,
                GradoId,
                SeccionId,
                Cupo,
                Activo
            )
            SELECT
                @TargetCycleId,
                source.GradoId,
                source.SeccionId,
                source.Cupo,
                1
            FROM dbo.GradoSeccionCiclo AS source
            WHERE source.CicloEscolarId = @SourceCycleId
              AND source.Activo = 1
              AND NOT EXISTS
              (
                  SELECT 1
                  FROM dbo.GradoSeccionCiclo AS target
                  WHERE target.CicloEscolarId = @TargetCycleId
                    AND target.GradoId = source.GradoId
                    AND target.SeccionId = source.SeccionId
              );
            """;

        foreach (var targetCycleId in
                 new[] { cycle2024Id, cycle2025Id })
        {
            await using var command =
                new SqlCommand(
                    sql,
                    connection,
                    transaction);

            command.Parameters.Add(
                new SqlParameter(
                    "@TargetCycleId",
                    SqlDbType.SmallInt)
                {
                    Value = targetCycleId
                });

            command.Parameters.Add(
                new SqlParameter(
                    "@SourceCycleId",
                    SqlDbType.SmallInt)
                {
                    Value = cycle2026Id
                });

            await command.ExecuteNonQueryAsync(cancellationToken);
        }
    }

    private static async Task<
        Dictionary<short, IReadOnlyList<GradeSectionInfo>>>
        ReadGradeSectionsAsync(
            SqlConnection connection,
            SqlTransaction transaction,
            IReadOnlyDictionary<short, CycleInfo> cycles,
            CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT
                ce.Anio,
                gsc.GradoId,
                gsc.SeccionId
            FROM dbo.GradoSeccionCiclo AS gsc
            JOIN dbo.CicloEscolar AS ce
              ON ce.CicloEscolarId = gsc.CicloEscolarId
            WHERE ce.Anio IN (2024, 2025, 2026)
              AND gsc.Activo = 1
            ORDER BY
                ce.Anio,
                gsc.GradoId,
                gsc.SeccionId;
            """;

        await using var command =
            new SqlCommand(
                sql,
                connection,
                transaction);

        await using var reader =
            await command.ExecuteReaderAsync(
                cancellationToken);

        var mutable =
            new Dictionary<short, List<GradeSectionInfo>>();

        while (await reader.ReadAsync(cancellationToken))
        {
            var year = reader.GetInt16(0);

            if (!mutable.TryGetValue(
                    year,
                    out var list))
            {
                list = new List<GradeSectionInfo>();
                mutable[year] = list;
            }

            list.Add(
                new GradeSectionInfo(
                    GradeId: reader.GetInt16(1),
                    SectionId: reader.GetInt16(2)));
        }

        var result =
            new Dictionary<
                short,
                IReadOnlyList<GradeSectionInfo>>();

        foreach (var year in cycles.Keys)
        {
            if (!mutable.TryGetValue(year, out var list)
                || list.Count != 15)
            {
                throw new InvalidOperationException(
                    $"El ciclo {year} debe tener exactamente "
                    + "15 combinaciones grado/sección activas "
                    + "para esta prueba.");
            }

            result[year] = list;
        }

        return result;
    }

    private static IReadOnlyList<SyntheticStudent>
        BuildSyntheticStudents()
    {
        var students =
            new List<SyntheticStudent>(
                SyntheticStudentCount);

        for (var number = 1;
             number <= SyntheticStudentCount;
             number++)
        {
            var baseGradeOrdinal =
                ((number - 1) % 13) + 1;

            var ageIn2024 =
                baseGradeOrdinal + 2;

            var birthYear =
                2024 - ageIn2024;

            students.Add(
                new SyntheticStudent(
                    Number: number,
                    Cui:
                        CuiPrefix
                        + number.ToString("D4"),
                    FirstName:
                        $"Stress{number:D4}",
                    LastName:
                        "PruebaCarga",
                    BirthDate:
                        new DateTime(
                            birthYear,
                            6,
                            ((number - 1) % 28) + 1),
                    MineducCode:
                        MineducPrefix
                        + number.ToString("D4"),
                    BaseGradeOrdinal:
                        baseGradeOrdinal));
        }

        return students;
    }

    private static async Task BulkInsertPersonsAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        IReadOnlyList<SyntheticStudent> students,
        CancellationToken cancellationToken)
    {
        var table = new DataTable();

        table.Columns.Add("CUI", typeof(string));
        table.Columns.Add("Nombres", typeof(string));
        table.Columns.Add("Apellidos", typeof(string));
        table.Columns.Add("FechaNacimiento", typeof(DateTime));
        table.Columns.Add("Activo", typeof(bool));

        foreach (var student in students)
        {
            table.Rows.Add(
                student.Cui,
                student.FirstName,
                student.LastName,
                student.BirthDate,
                true);
        }

        await WriteBulkAsync(
            connection,
            transaction,
            "dbo.Persona",
            table,
            cancellationToken);
    }

    private static async Task BulkInsertStudentsAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        IReadOnlyList<SyntheticStudent> students,
        IReadOnlyDictionary<int, long> personaIds,
        CancellationToken cancellationToken)
    {
        var table = new DataTable();

        table.Columns.Add("PersonaId", typeof(long));
        table.Columns.Add("CodigoMineduc", typeof(string));
        table.Columns.Add("Activo", typeof(bool));

        foreach (var student in students)
        {
            table.Rows.Add(
                personaIds[student.Number],
                student.MineducCode,
                true);
        }

        await WriteBulkAsync(
            connection,
            transaction,
            "dbo.Estudiante",
            table,
            cancellationToken);
    }

    private static async Task BulkInsertEnrollmentsAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        Guid actorUserId,
        IReadOnlyDictionary<short, CycleInfo> cycles,
        IReadOnlyDictionary<
            short,
            IReadOnlyList<GradeSectionInfo>> gradeSections,
        IReadOnlyList<SyntheticStudent> students,
        IReadOnlyDictionary<int, long> studentIds,
        CancellationToken cancellationToken)
    {
        var table = new DataTable();

        table.Columns.Add(
            "EstudianteId",
            typeof(long));
        table.Columns.Add(
            "CicloEscolarId",
            typeof(short));
        table.Columns.Add(
            "GradoId",
            typeof(short));
        table.Columns.Add(
            "SeccionId",
            typeof(short));
        table.Columns.Add(
            "FechaInscripcion",
            typeof(DateTime));
        table.Columns.Add(
            "Estado",
            typeof(string));
        table.Columns.Add(
            "RegistradoPorUsuarioId",
            typeof(Guid));

        foreach (var student in students)
        {
            foreach (short year in
                     new short[] { 2024, 2025, 2026 })
            {
                var progressionOffset =
                    year - 2024;

                var ordinal =
                    student.BaseGradeOrdinal
                    + progressionOffset;

                var gradeSection =
                    gradeSections[year][ordinal - 1];

                table.Rows.Add(
                    studentIds[student.Number],
                    cycles[year].Id,
                    gradeSection.GradeId,
                    gradeSection.SectionId,
                    cycles[year].StartDate,
                    "ACTIVA",
                    actorUserId);
            }
        }

        await WriteBulkAsync(
            connection,
            transaction,
            "dbo.InscripcionEstudiante",
            table,
            cancellationToken);
    }

    private static DataTable BuildAttendanceTable(
        Guid actorUserId,
        IReadOnlyDictionary<short, CycleInfo> cycles,
        IReadOnlyList<SyntheticStudent> students,
        IReadOnlyDictionary<
            (int StudentNumber, short Year),
            long> enrollmentIds)
    {
        var table = new DataTable();

        table.Columns.Add("Fecha", typeof(DateTime));
        table.Columns.Add(
            "InscripcionEstudianteId",
            typeof(long));
        table.Columns.Add("Estado", typeof(string));
        table.Columns.Add(
            "Observacion",
            typeof(string));
        table.Columns.Add(
            "RegistradoPorUsuarioId",
            typeof(Guid));

        var sequence = 0;

        foreach (short year in
                 new short[] { 2024, 2025, 2026 })
        {
            var dates =
                GenerateWeekdays(
                    cycles[year].StartDate,
                    RequiredWeekdaysByYear[year]);

            foreach (var date in dates)
            {
                foreach (var student in students)
                {
                    var state =
                        GetAttendanceState(sequence);

                    table.Rows.Add(
                        date,
                        enrollmentIds[
                            (student.Number, year)],
                        state,
                        state == "PRESENTE"
                            ? DBNull.Value
                            : "Dato sintético stress test",
                        actorUserId);

                    sequence++;
                }
            }
        }

        return table;
    }

    private static string GetAttendanceState(
        int zeroBasedSequence)
    {
        return (zeroBasedSequence % 20) switch
        {
            0 => "AUSENTE",
            1 => "TARDANZA",
            2 => "AUSENCIA_JUSTIFICADA",
            _ => "PRESENTE"
        };
    }

    private static IReadOnlyList<DateTime>
        GenerateWeekdays(
            DateTime startDate,
            int count)
    {
        var dates = new List<DateTime>(count);
        var current = startDate.Date;

        while (dates.Count < count)
        {
            if (current.DayOfWeek
                is not DayOfWeek.Saturday
                and not DayOfWeek.Sunday)
            {
                dates.Add(current);
            }

            current = current.AddDays(1);
        }

        return dates;
    }

    private static async Task<
        Dictionary<int, long>>
        ReadSyntheticPersonaIdsAsync(
            SqlConnection connection,
            SqlTransaction transaction,
            CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT PersonaId, CUI
            FROM dbo.Persona
            WHERE CUI LIKE '990000000%';
            """;

        await using var command =
            new SqlCommand(
                sql,
                connection,
                transaction);

        await using var reader =
            await command.ExecuteReaderAsync(
                cancellationToken);

        var result = new Dictionary<int, long>();

        while (await reader.ReadAsync(cancellationToken))
        {
            var cui = reader.GetString(1).Trim();
            var number =
                int.Parse(cui[^4..]);

            result[number] = reader.GetInt64(0);
        }

        return result;
    }

    private static async Task<
        Dictionary<int, long>>
        ReadSyntheticStudentIdsAsync(
            SqlConnection connection,
            SqlTransaction transaction,
            CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT
                e.EstudianteId,
                p.CUI
            FROM dbo.Estudiante AS e
            JOIN dbo.Persona AS p
              ON p.PersonaId = e.PersonaId
            WHERE p.CUI LIKE '990000000%';
            """;

        await using var command =
            new SqlCommand(
                sql,
                connection,
                transaction);

        await using var reader =
            await command.ExecuteReaderAsync(
                cancellationToken);

        var result = new Dictionary<int, long>();

        while (await reader.ReadAsync(cancellationToken))
        {
            var cui = reader.GetString(1).Trim();
            var number =
                int.Parse(cui[^4..]);

            result[number] = reader.GetInt64(0);
        }

        return result;
    }

    private static async Task<
        Dictionary<(int StudentNumber, short Year), long>>
        ReadSyntheticEnrollmentIdsAsync(
            SqlConnection connection,
            SqlTransaction transaction,
            CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT
                ie.InscripcionEstudianteId,
                p.CUI,
                ce.Anio
            FROM dbo.InscripcionEstudiante AS ie
            JOIN dbo.Estudiante AS e
              ON e.EstudianteId = ie.EstudianteId
            JOIN dbo.Persona AS p
              ON p.PersonaId = e.PersonaId
            JOIN dbo.CicloEscolar AS ce
              ON ce.CicloEscolarId = ie.CicloEscolarId
            WHERE p.CUI LIKE '990000000%'
              AND ce.Anio IN (2024, 2025, 2026);
            """;

        await using var command =
            new SqlCommand(
                sql,
                connection,
                transaction);

        await using var reader =
            await command.ExecuteReaderAsync(
                cancellationToken);

        var result =
            new Dictionary<
                (int StudentNumber, short Year),
                long>();

        while (await reader.ReadAsync(cancellationToken))
        {
            var cui = reader.GetString(1).Trim();
            var number =
                int.Parse(cui[^4..]);
            var year = reader.GetInt16(2);

            result[(number, year)] =
                reader.GetInt64(0);
        }

        return result;
    }

    private static async Task<
        IReadOnlyCollection<SeedYearResult>>
        ReadYearAndPartitionResultsAsync(
            SqlConnection connection,
            SqlTransaction transaction,
            CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT
                ce.Anio,
                $PARTITION.pf_AsistenciaEstudiante_Fecha(a.Fecha)
                    AS NumeroParticion,
                COUNT(*) AS Filas
            FROM dbo.AsistenciaEstudiante AS a
            JOIN dbo.InscripcionEstudiante AS ie
              ON ie.InscripcionEstudianteId =
                 a.InscripcionEstudianteId
            JOIN dbo.Estudiante AS e
              ON e.EstudianteId = ie.EstudianteId
            JOIN dbo.Persona AS p
              ON p.PersonaId = e.PersonaId
            JOIN dbo.CicloEscolar AS ce
              ON ce.CicloEscolarId = ie.CicloEscolarId
            WHERE p.CUI LIKE '990000000%'
            GROUP BY
                ce.Anio,
                $PARTITION.pf_AsistenciaEstudiante_Fecha(a.Fecha)
            ORDER BY ce.Anio;
            """;

        await using var command =
            new SqlCommand(
                sql,
                connection,
                transaction);

        await using var reader =
            await command.ExecuteReaderAsync(
                cancellationToken);

        var result = new List<SeedYearResult>();

        while (await reader.ReadAsync(cancellationToken))
        {
            result.Add(
                new SeedYearResult(
                    Year: reader.GetInt16(0),
                    Partition: reader.GetInt32(1),
                    Rows: reader.GetInt32(2)));
        }

        return result;
    }

    private static async Task<
        IReadOnlyCollection<SeedStateResult>>
        ReadStateResultsAsync(
            SqlConnection connection,
            SqlTransaction transaction,
            CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT
                a.Estado,
                COUNT(*) AS Filas
            FROM dbo.AsistenciaEstudiante AS a
            JOIN dbo.InscripcionEstudiante AS ie
              ON ie.InscripcionEstudianteId =
                 a.InscripcionEstudianteId
            JOIN dbo.Estudiante AS e
              ON e.EstudianteId = ie.EstudianteId
            JOIN dbo.Persona AS p
              ON p.PersonaId = e.PersonaId
            WHERE p.CUI LIKE '990000000%'
            GROUP BY a.Estado
            ORDER BY a.Estado;
            """;

        await using var command =
            new SqlCommand(
                sql,
                connection,
                transaction);

        await using var reader =
            await command.ExecuteReaderAsync(
                cancellationToken);

        var result = new List<SeedStateResult>();

        while (await reader.ReadAsync(cancellationToken))
        {
            result.Add(
                new SeedStateResult(
                    State: reader.GetString(0),
                    Rows: reader.GetInt32(1)));
        }

        return result;
    }

    private static async Task<SeedPersistedResult>
        ReadPersistedSyntheticCountsAsync(
            SqlConnection connection,
            CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT
                (
                    SELECT COUNT(*)
                    FROM dbo.Persona
                    WHERE CUI LIKE '990000000%'
                ) AS Personas,
                (
                    SELECT COUNT(*)
                    FROM dbo.Estudiante AS e
                    JOIN dbo.Persona AS p
                      ON p.PersonaId = e.PersonaId
                    WHERE p.CUI LIKE '990000000%'
                ) AS Estudiantes,
                (
                    SELECT COUNT(*)
                    FROM dbo.InscripcionEstudiante AS ie
                    JOIN dbo.Estudiante AS e
                      ON e.EstudianteId = ie.EstudianteId
                    JOIN dbo.Persona AS p
                      ON p.PersonaId = e.PersonaId
                    WHERE p.CUI LIKE '990000000%'
                ) AS Inscripciones,
                (
                    SELECT COUNT(*)
                    FROM dbo.AsistenciaEstudiante AS a
                    JOIN dbo.InscripcionEstudiante AS ie
                      ON ie.InscripcionEstudianteId =
                         a.InscripcionEstudianteId
                    JOIN dbo.Estudiante AS e
                      ON e.EstudianteId = ie.EstudianteId
                    JOIN dbo.Persona AS p
                      ON p.PersonaId = e.PersonaId
                    WHERE p.CUI LIKE '990000000%'
                ) AS Asistencias;
            """;

        await using var command =
            new SqlCommand(sql, connection);

        await using var reader =
            await command.ExecuteReaderAsync(
                cancellationToken);

        if (!await reader.ReadAsync(cancellationToken))
        {
            throw new InvalidOperationException(
                "No fue posible validar los conteos "
                + "persistidos del stress test.");
        }

        return new SeedPersistedResult(
            Persons: reader.GetInt32(0),
            Students: reader.GetInt32(1),
            Enrollments: reader.GetInt32(2),
            Attendances: reader.GetInt32(3));
    }

    private static async Task WriteBulkAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        string destinationTable,
        DataTable source,
        CancellationToken cancellationToken)
    {
        using var bulkCopy =
            new SqlBulkCopy(
                connection,
                SqlBulkCopyOptions.CheckConstraints
                | SqlBulkCopyOptions.FireTriggers
                | SqlBulkCopyOptions.TableLock,
                transaction)
            {
                DestinationTableName = destinationTable,
                BatchSize = 5_000,
                BulkCopyTimeout = 180,
                EnableStreaming = true
            };

        foreach (DataColumn column in source.Columns)
        {
            bulkCopy.ColumnMappings.Add(
                column.ColumnName,
                column.ColumnName);
        }

        await bulkCopy.WriteToServerAsync(
            source,
            cancellationToken);
    }

    private static async Task BulkInsertAttendanceAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        DataTable attendanceTable,
        CancellationToken cancellationToken)
    {
        await WriteBulkAsync(
            connection,
            transaction,
            "dbo.AsistenciaEstudiante",
            attendanceTable,
            cancellationToken);
    }

    private static void ValidateYearResults(
        IReadOnlyCollection<SeedYearResult> results)
    {
        if (results.Count != 3)
        {
            throw new InvalidOperationException(
                "La distribución por año/partición no produjo "
                + "exactamente tres resultados.");
        }

        foreach (var result in results)
        {
            if (!ExpectedRowsByYear.TryGetValue(
                    result.Year,
                    out var expectedRows)
                || !ExpectedPartitionByYear.TryGetValue(
                    result.Year,
                    out var expectedPartition))
            {
                throw new InvalidOperationException(
                    $"Año inesperado en el stress test: "
                    + $"{result.Year}.");
            }

            if (result.Rows != expectedRows
                || result.Partition != expectedPartition)
            {
                throw new InvalidOperationException(
                    $"Resultado inesperado para {result.Year}: "
                    + $"partición={result.Partition}, "
                    + $"filas={result.Rows}. "
                    + $"Esperado: partición={expectedPartition}, "
                    + $"filas={expectedRows}.");
            }
        }
    }

    private static void ValidateStateResults(
        IReadOnlyCollection<SeedStateResult> results)
    {
        var expected =
            new Dictionary<string, int>(
                StringComparer.Ordinal)
            {
                ["AUSENCIA_JUSTIFICADA"] = 2_500,
                ["AUSENTE"] = 2_500,
                ["PRESENTE"] = 42_500,
                ["TARDANZA"] = 2_500
            };

        if (results.Count != expected.Count)
        {
            throw new InvalidOperationException(
                "La distribución de estados no contiene "
                + "los cuatro estados esperados.");
        }

        foreach (var result in results)
        {
            if (!expected.TryGetValue(
                    result.State,
                    out var expectedRows)
                || result.Rows != expectedRows)
            {
                throw new InvalidOperationException(
                    $"Distribución inesperada para "
                    + $"{result.State}: {result.Rows}.");
            }
        }
    }

    private static void ValidateExactCount(
        int actual,
        int expected,
        string description)
    {
        if (actual != expected)
        {
            throw new InvalidOperationException(
                $"Conteo inválido de {description}. "
                + $"Esperado={expected}; Actual={actual}.");
        }
    }

    private sealed record CycleDefinition(
        short Year,
        DateTime StartDate,
        DateTime EndDate);

    private sealed record CycleInfo(
        short Id,
        short Year,
        DateTime StartDate,
        DateTime EndDate);

    private sealed record GradeSectionInfo(
        short GradeId,
        short SectionId);

    private sealed record SyntheticStudent(
        int Number,
        string Cui,
        string FirstName,
        string LastName,
        DateTime BirthDate,
        string MineducCode,
        int BaseGradeOrdinal);
}
