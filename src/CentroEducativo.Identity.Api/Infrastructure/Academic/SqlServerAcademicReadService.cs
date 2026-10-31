using CentroEducativo.Identity.Api.Application.Abstractions.Academic;
using CentroEducativo.Identity.Api.Application.Academic;
using Microsoft.Data.SqlClient;
using System.Data;

namespace CentroEducativo.Identity.Api.Infrastructure.Academic;

public sealed class SqlServerAcademicReadService
    : IAcademicReadService
{
    private readonly string _connectionString;

    public SqlServerAcademicReadService(
        string connectionString)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(
            connectionString);

        _connectionString = connectionString;
    }

    public async Task<
        IReadOnlyCollection<AcademicCycleReadModel>>
        GetCyclesAsync(
            CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT
                CicloEscolarId,
                Anio,
                FechaInicio,
                FechaFin,
                Activo
            FROM dbo.CicloEscolar
            ORDER BY Anio DESC;
            """;

        var result =
            new List<AcademicCycleReadModel>();

        await using var connection =
            new SqlConnection(_connectionString);

        await connection.OpenAsync(
            cancellationToken);

        await using var command =
            new SqlCommand(sql, connection);

        await using var reader =
            await command.ExecuteReaderAsync(
                cancellationToken);

        while (
            await reader.ReadAsync(
                cancellationToken))
        {
            result.Add(
                new AcademicCycleReadModel(
                    reader.GetInt16(0),
                    reader.GetInt16(1),
                    DateOnly.FromDateTime(
                        reader.GetDateTime(2)),
                    DateOnly.FromDateTime(
                        reader.GetDateTime(3)),
                    reader.GetBoolean(4)));
        }

        return result;
    }

    public async Task<
        IReadOnlyCollection<AcademicGroupReadModel>>
        GetGroupsAsync(
            short cicloEscolarId,
            CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT
                gsc.GradoSeccionCicloId,
                gsc.CicloEscolarId,
                g.GradoId,
                g.Codigo,
                g.Nombre,
                s.SeccionId,
                s.Codigo,
                s.Nombre,
                gsc.Cupo,
                gsc.Activo,
                COUNT_BIG(
                    ie.InscripcionEstudianteId
                ) AS InscritosActivos
            FROM dbo.GradoSeccionCiclo AS gsc
            INNER JOIN dbo.Grado AS g
                ON g.GradoId = gsc.GradoId
            INNER JOIN dbo.Seccion AS s
                ON s.SeccionId = gsc.SeccionId
            LEFT JOIN dbo.InscripcionEstudiante AS ie
                ON ie.CicloEscolarId =
                    gsc.CicloEscolarId
               AND ie.GradoId =
                    gsc.GradoId
               AND ie.SeccionId =
                    gsc.SeccionId
               AND ie.Estado = 'ACTIVA'
            WHERE
                gsc.CicloEscolarId =
                    @CicloEscolarId
            GROUP BY
                gsc.GradoSeccionCicloId,
                gsc.CicloEscolarId,
                g.GradoId,
                g.Codigo,
                g.Nombre,
                s.SeccionId,
                s.Codigo,
                s.Nombre,
                gsc.Cupo,
                gsc.Activo
            ORDER BY
                g.GradoId,
                s.Codigo;
            """;

        var result =
            new List<AcademicGroupReadModel>();

        await using var connection =
            new SqlConnection(_connectionString);

        await connection.OpenAsync(
            cancellationToken);

        await using var command =
            new SqlCommand(sql, connection);

        command.Parameters.Add(
            new SqlParameter(
                "@CicloEscolarId",
                SqlDbType.SmallInt)
            {
                Value = cicloEscolarId
            });

        await using var reader =
            await command.ExecuteReaderAsync(
                cancellationToken);

        while (
            await reader.ReadAsync(
                cancellationToken))
        {
            var cupoOrdinal = 8;

            result.Add(
                new AcademicGroupReadModel(
                    reader.GetInt64(0),
                    reader.GetInt16(1),
                    reader.GetInt16(2),
                    reader.GetString(3),
                    reader.GetString(4),
                    reader.GetInt16(5),
                    reader.GetString(6),
                    reader.GetString(7),

                    reader.IsDBNull(cupoOrdinal)
                        ? null
                        : reader.GetInt16(
                            cupoOrdinal),

                    reader.GetBoolean(9),
                    reader.GetInt64(10)));
        }

        return result;
    }

    public async Task<
        IReadOnlyCollection<AcademicCourseReadModel>>
        GetCoursesAsync(
            long gradoSeccionCicloId,
            CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT
                oc.OfertaCursoId,
                c.CursoId,
                c.Codigo,
                c.Nombre,
                oc.PeriodosSemanalesEsperados,
                oc.Activo,
                adc.AsignacionDocenteCursoId,
                adc.DocenteId,
                CASE
                    WHEN p.PersonaId IS NOT NULL
                    THEN CONCAT(
                        p.Nombres,
                        N' ',
                        p.Apellidos
                    )
                    ELSE u.UserName
                END AS DocenteNombre
            FROM dbo.OfertaCurso AS oc
            INNER JOIN dbo.Curso AS c
                ON c.CursoId = oc.CursoId

            LEFT JOIN dbo.AsignacionDocenteCurso AS adc
                ON adc.OfertaCursoId =
                    oc.OfertaCursoId
               AND adc.VigenteHasta IS NULL

            LEFT JOIN dbo.Docente AS d
                ON d.PersonalId =
                    adc.DocenteId

            LEFT JOIN dbo.PersonalInstitucional AS pi
                ON pi.PersonalId =
                    d.PersonalId

            LEFT JOIN dbo.Usuarios AS u
                ON u.Id =
                    pi.UsuarioId

            LEFT JOIN dbo.Persona AS p
                ON p.PersonaId =
                    u.PersonaId

            WHERE
                oc.GradoSeccionCicloId =
                    @GradoSeccionCicloId

            ORDER BY
                c.Nombre;
            """;

        var result =
            new List<AcademicCourseReadModel>();

        await using var connection =
            new SqlConnection(_connectionString);

        await connection.OpenAsync(
            cancellationToken);

        await using var command =
            new SqlCommand(sql, connection);

        command.Parameters.Add(
            new SqlParameter(
                "@GradoSeccionCicloId",
                SqlDbType.BigInt)
            {
                Value = gradoSeccionCicloId
            });

        await using var reader =
            await command.ExecuteReaderAsync(
                cancellationToken);

        while (
            await reader.ReadAsync(
                cancellationToken))
        {
            result.Add(
                new AcademicCourseReadModel(
                    reader.GetInt64(0),
                    reader.GetInt16(1),
                    reader.GetString(2),
                    reader.GetString(3),
                    reader.GetByte(4),
                    reader.GetBoolean(5),

                    reader.IsDBNull(6)
                        ? null
                        : reader.GetInt64(6),

                    reader.IsDBNull(7)
                        ? null
                        : reader.GetInt64(7),

                    reader.IsDBNull(8)
                        ? null
                        : reader.GetString(8)));
        }

        return result;
    }

    public async Task<
        IReadOnlyCollection<AcademicTeacherReadModel>>
        GetTeachersAsync(
            CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT
                d.PersonalId,
                pi.CodigoPersonal,
                u.UserName,
                CASE
                    WHEN p.PersonaId IS NOT NULL
                    THEN CONCAT(
                        p.Nombres,
                        N' ',
                        p.Apellidos
                    )
                    ELSE u.UserName
                END AS NombreCompleto,
                d.Especialidad,
                pi.Activo
            FROM dbo.Docente AS d
            INNER JOIN dbo.PersonalInstitucional AS pi
                ON pi.PersonalId =
                    d.PersonalId
            INNER JOIN dbo.Usuarios AS u
                ON u.Id =
                    pi.UsuarioId
            LEFT JOIN dbo.Persona AS p
                ON p.PersonaId =
                    u.PersonaId
            WHERE
                pi.Activo = 1
                AND u.Activo = 1
            ORDER BY
                p.Apellidos,
                p.Nombres,
                u.UserName;
            """;

        var result =
            new List<AcademicTeacherReadModel>();

        await using var connection =
            new SqlConnection(_connectionString);

        await connection.OpenAsync(
            cancellationToken);

        await using var command =
            new SqlCommand(sql, connection);

        await using var reader =
            await command.ExecuteReaderAsync(
                cancellationToken);

        while (
            await reader.ReadAsync(
                cancellationToken))
        {
            result.Add(
                new AcademicTeacherReadModel(
                    reader.GetInt64(0),
                    reader.GetString(1),
                    reader.GetString(2),
                    reader.GetString(3),

                    reader.IsDBNull(4)
                        ? null
                        : reader.GetString(4),

                    reader.GetBoolean(5)));
        }

        return result;
    }
}