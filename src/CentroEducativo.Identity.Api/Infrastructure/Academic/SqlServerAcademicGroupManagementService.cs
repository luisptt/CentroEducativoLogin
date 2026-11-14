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

public sealed class SqlServerAcademicGroupManagementService
    : IAcademicGroupManagementService
{
    private readonly ApplicationDbContext _dbContext;
    private readonly IAuditOutboxService _auditOutboxService;

    public SqlServerAcademicGroupManagementService(
        ApplicationDbContext dbContext,
        IAuditOutboxService auditOutboxService)
    {
        _dbContext = dbContext;
        _auditOutboxService = auditOutboxService;
    }

    public async Task<AcademicGroupCatalogs> GetCatalogsAsync(
        CancellationToken cancellationToken = default)
    {
        const string sql = """
            SELECT
                g.GradoId,
                n.Nombre,
                g.Codigo,
                g.Nombre
            FROM dbo.Grado AS g
            INNER JOIN dbo.NivelEducativo AS n
                ON n.NivelEducativoId = g.NivelEducativoId
            WHERE g.Activo = 1 AND n.Activo = 1
            ORDER BY n.Orden, g.OrdenEnNivel;

            SELECT SeccionId, Codigo, Nombre
            FROM dbo.Seccion
            WHERE Activo = 1
            ORDER BY Codigo;
            """;

        var grades = new List<AcademicGradeOption>();
        var sections = new List<AcademicSectionOption>();

        var connectionString =
            _dbContext.Database.GetConnectionString()
            ?? throw new InvalidOperationException(
                "No se encontro la conexion SQL.");

        await using var connection =
            new SqlConnection(connectionString);

        await connection.OpenAsync(cancellationToken);

        await using var command =
            new SqlCommand(sql, connection);

        await using var reader =
            await command.ExecuteReaderAsync(cancellationToken);

        while (await reader.ReadAsync(cancellationToken))
        {
            grades.Add(new AcademicGradeOption(
                reader.GetInt16(0),
                reader.GetString(1),
                reader.GetString(2),
                reader.GetString(3)));
        }

        await reader.NextResultAsync(cancellationToken);

        while (await reader.ReadAsync(cancellationToken))
        {
            sections.Add(new AcademicSectionOption(
                reader.GetInt16(0),
                reader.GetString(1),
                reader.GetString(2)));
        }

        return new AcademicGroupCatalogs(grades, sections);
    }

    public async Task<CreateAcademicGroupResult> CreateAsync(
        CreateAcademicGroupCommand request,
        CancellationToken cancellationToken = default)
    {
        if (request.CicloEscolarId <= 0 ||
            request.GradoId <= 0 ||
            request.SeccionId <= 0)
        {
            return CreateAcademicGroupResult.Failure(
                "Group.Invalid",
                "Debe seleccionar un ciclo, grado y sección válidos.");
        }

        if (request.Cupo.HasValue && request.Cupo.Value <= 0)
        {
            return CreateAcademicGroupResult.Failure(
                "Group.InvalidCapacity",
                "El cupo debe ser mayor que cero.");
        }

        if (request.ActorUserId == Guid.Empty)
        {
            return CreateAcademicGroupResult.Failure(
                "Group.InvalidActor",
                "No se pudo identificar al usuario.");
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

                const string contextSql = """
                    SELECT
                        g.Codigo,
                        g.Nombre,
                        s.Codigo,
                        s.Nombre
                    FROM dbo.CicloEscolar AS ce
                    INNER JOIN dbo.Grado AS g
                        ON g.GradoId = @GradoId
                    INNER JOIN dbo.NivelEducativo AS n
                        ON n.NivelEducativoId = g.NivelEducativoId
                    INNER JOIN dbo.Seccion AS s
                        ON s.SeccionId = @SeccionId
                    WHERE
                        ce.CicloEscolarId = @CicloEscolarId
                        AND g.Activo = 1
                        AND n.Activo = 1
                        AND s.Activo = 1;
                    """;

                string? gradoCodigo = null;
                string? gradoNombre = null;
                string? seccionCodigo = null;
                string? seccionNombre = null;

                await using (var contextCommand =
                    new SqlCommand(
                        contextSql,
                        connection,
                        sqlTransaction))
                {
                    AddIds(contextCommand, request);

                    await using var reader =
                        await contextCommand.ExecuteReaderAsync(
                            cancellationToken);

                    if (await reader.ReadAsync(cancellationToken))
                    {
                        gradoCodigo = reader.GetString(0);
                        gradoNombre = reader.GetString(1);
                        seccionCodigo = reader.GetString(2);
                        seccionNombre = reader.GetString(3);
                    }
                }

                if (gradoCodigo is null ||
                    gradoNombre is null ||
                    seccionCodigo is null ||
                    seccionNombre is null)
                {
                    await transaction.RollbackAsync(cancellationToken);

                    return CreateAcademicGroupResult.Failure(
                        "Group.CatalogNotFound",
                        "El ciclo, grado o sección no existe o no está disponible.");
                }

                const string existsSql = """
                    SELECT COUNT_BIG(*)
                    FROM dbo.GradoSeccionCiclo
                        WITH (UPDLOCK, HOLDLOCK)
                    WHERE CicloEscolarId = @CicloEscolarId
                      AND GradoId = @GradoId
                      AND SeccionId = @SeccionId;
                    """;

                await using (var existsCommand =
                    new SqlCommand(
                        existsSql,
                        connection,
                        sqlTransaction))
                {
                    AddIds(existsCommand, request);

                    var count = Convert.ToInt64(
                        await existsCommand.ExecuteScalarAsync(
                            cancellationToken));

                    if (count > 0)
                    {
                        await transaction.RollbackAsync(
                            cancellationToken);

                        return CreateAcademicGroupResult.Failure(
                            "Group.AlreadyExists",
                            "Esta clase ya existe en el ciclo seleccionado.");
                    }
                }

                const string insertSql = """
                    INSERT INTO dbo.GradoSeccionCiclo
                    (
                        CicloEscolarId,
                        GradoId,
                        SeccionId,
                        Cupo,
                        Activo
                    )
                    OUTPUT INSERTED.GradoSeccionCicloId
                    VALUES
                    (
                        @CicloEscolarId,
                        @GradoId,
                        @SeccionId,
                        @Cupo,
                        1
                    );
                    """;

                long insertedId;

                await using (var insertCommand =
                    new SqlCommand(
                        insertSql,
                        connection,
                        sqlTransaction))
                {
                    AddIds(insertCommand, request);

                    insertCommand.Parameters.Add(
                        "@Cupo",
                        SqlDbType.SmallInt
                    ).Value = request.Cupo.HasValue
                        ? (object)request.Cupo.Value
                        : DBNull.Value;

                    insertedId = Convert.ToInt64(
                        await insertCommand.ExecuteScalarAsync(
                            cancellationToken));
                }

                var created = new AcademicGroupReadModel(
                    insertedId,
                    request.CicloEscolarId,
                    request.GradoId,
                    gradoCodigo,
                    gradoNombre,
                    request.SeccionId,
                    seccionCodigo,
                    seccionNombre,
                    request.Cupo,
                    true,
                    0L);

                _auditOutboxService.Enqueue(
                    new AuditEvent(
                        EventType: "GradoSeccionCicloCreado",
                        AggregateType: "GradoSeccionCiclo",
                        AggregateId: insertedId.ToString(),
                        WasSuccessful: true,
                        Before: null,
                        After: created,
                        ActorUserId: request.ActorUserId,
                        ActorRole: ApplicationRoles.Director));

                await _dbContext.SaveChangesAsync(
                    cancellationToken);

                await transaction.CommitAsync(
                    cancellationToken);

                return CreateAcademicGroupResult.Success(created);
            }
            catch (SqlException ex) when (
                ex.Number is 2601 or 2627)
            {
                await transaction.RollbackAsync(
                    CancellationToken.None);

                _dbContext.ChangeTracker.Clear();

                return CreateAcademicGroupResult.Failure(
                    "Group.AlreadyExists",
                    "La clase ya está registrada en el ciclo.");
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
                    // Conservar la excepción original.
                }

                _dbContext.ChangeTracker.Clear();
                throw;
            }
        });
    }

    private static void AddIds(
        SqlCommand command,
        CreateAcademicGroupCommand request)
    {
        command.Parameters.Add(
            "@CicloEscolarId",
            SqlDbType.SmallInt
        ).Value = request.CicloEscolarId;

        command.Parameters.Add(
            "@GradoId",
            SqlDbType.SmallInt
        ).Value = request.GradoId;

        command.Parameters.Add(
            "@SeccionId",
            SqlDbType.SmallInt
        ).Value = request.SeccionId;
    }
}