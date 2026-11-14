using System.Data;
using CentroEducativo.Identity.Api.Application.Abstractions.Academic;
using CentroEducativo.Identity.Api.Application.Academic;
using Microsoft.Data.SqlClient;

namespace CentroEducativo.Identity.Api.Infrastructure.Academic;

public sealed class SqlServerAcademicScheduleReadService
    : IAcademicScheduleReadService
{
    private readonly string _connectionString;

    public SqlServerAcademicScheduleReadService(
        string connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new ArgumentException(
                "La cadena de conexiÃ³n SQL no estÃ¡ configurada.",
                nameof(connectionString));
        }

        _connectionString = connectionString;
    }

    public async Task<AcademicScheduleReadModel?>
        GetScheduleAsync(
            long gradoSeccionCicloId,
            CancellationToken cancellationToken = default)
    {
        await using var connection =
            new SqlConnection(_connectionString);

        await connection.OpenAsync(
            cancellationToken);

        var header =
            await GetHeaderAsync(
                connection,
                gradoSeccionCicloId,
                cancellationToken);

        if (header is null)
        {
            return null;
        }

        var blocks =
            await GetBlocksAsync(
                connection,
                header.PlantillaHorarioId,
                cancellationToken);

        var entries =
            await GetEntriesAsync(
                connection,
                header.HorarioAcademicoId,
                cancellationToken);

        return new AcademicScheduleReadModel(
            header,
            blocks,
            entries);
    }

    private static async Task<
        AcademicScheduleHeaderReadModel?>
        GetHeaderAsync(
            SqlConnection connection,
            long gradoSeccionCicloId,
            CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT TOP (1)
                ha.HorarioAcademicoId,
                ha.GradoSeccionCicloId,
                ha.VersionNumero,
                ha.Estado,
                ha.PlantillaHorarioId,
                ph.Codigo,
                ph.Nombre
            FROM dbo.HorarioAcademico ha
            INNER JOIN dbo.PlantillaHorario ph
                ON ph.PlantillaHorarioId =
                   ha.PlantillaHorarioId
            WHERE ha.GradoSeccionCicloId =
                  @GradoSeccionCicloId
            ORDER BY
                ha.VersionNumero DESC,
                ha.HorarioAcademicoId DESC;
            """;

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

        if (!await reader.ReadAsync(
                cancellationToken))
        {
            return null;
        }

        return new AcademicScheduleHeaderReadModel(
            HorarioAcademicoId:
                reader.GetInt64(0),

            GradoSeccionCicloId:
                reader.GetInt64(1),

            VersionNumero:
                reader.GetInt16(2),

            Estado:
                reader.GetString(3),

            PlantillaHorarioId:
                reader.GetByte(4),

            PlantillaCodigo:
                reader.GetString(5),

            PlantillaNombre:
                reader.GetString(6));
    }

    private static async Task<
        IReadOnlyCollection<
            AcademicScheduleBlockReadModel>>
        GetBlocksAsync(
            SqlConnection connection,
            byte plantillaHorarioId,
            CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT
                BloqueHorarioId,
                Orden,
                HoraInicio,
                HoraFin,
                Tipo,
                Nombre
            FROM dbo.BloqueHorario
            WHERE PlantillaHorarioId =
                  @PlantillaHorarioId
            ORDER BY Orden;
            """;

        await using var command =
            new SqlCommand(sql, connection);

        command.Parameters.Add(
            new SqlParameter(
                "@PlantillaHorarioId",
                SqlDbType.TinyInt)
            {
                Value = plantillaHorarioId
            });

        var result =
            new List<
                AcademicScheduleBlockReadModel>();

        await using var reader =
            await command.ExecuteReaderAsync(
                cancellationToken);

        while (await reader.ReadAsync(
                   cancellationToken))
        {
            result.Add(
                new AcademicScheduleBlockReadModel(
                    BloqueHorarioId:
                        reader.GetByte(0),

                    Orden:
                        reader.GetByte(1),

                    HoraInicio:
                        TimeOnly.FromTimeSpan(
                            reader.GetTimeSpan(2)),

                    HoraFin:
                        TimeOnly.FromTimeSpan(
                            reader.GetTimeSpan(3)),

                    Tipo:
                        reader.GetString(4),

                    Nombre:
                        reader.GetString(5)));
        }

        return result;
    }

    private static async Task<
        IReadOnlyCollection<
            AcademicScheduleEntryReadModel>>
        GetEntriesAsync(
            SqlConnection connection,
            long horarioAcademicoId,
            CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT
                hc.HorarioCursoId,
                hc.DiaSemana,
                hc.BloqueHorarioId,
                hc.OfertaCursoId,
                c.Codigo,
                c.Nombre,
                gh.GrupoHorarioId,
                gh.Codigo,
                gh.Nombre,
                gh.EsGrupoCompleto,
                adc.DocenteId,
                CASE
                    WHEN adc.DocenteId IS NULL
                        THEN NULL
                    WHEN p.PersonaId IS NOT NULL THEN CONCAT(
                        p.Nombres,
                        N' ',
                        p.Apellidos)
                    ELSE u.UserName
                END AS DocenteNombre
            FROM dbo.HorarioCurso hc

            INNER JOIN dbo.OfertaCurso oc
                ON oc.OfertaCursoId =
                   hc.OfertaCursoId

            INNER JOIN dbo.Curso c
                ON c.CursoId =
                   oc.CursoId

            INNER JOIN dbo.GrupoHorario gh
                ON gh.GrupoHorarioId =
                   hc.GrupoHorarioId

            LEFT JOIN dbo.AsignacionDocenteCurso adc
                ON adc.OfertaCursoId =
                   hc.OfertaCursoId
               AND adc.VigenteHasta IS NULL

            LEFT JOIN dbo.Docente d
                ON d.PersonalId =
                   adc.DocenteId

            LEFT JOIN dbo.PersonalInstitucional pi
                ON pi.PersonalId =
                   d.PersonalId

            LEFT JOIN dbo.Usuarios u
                ON u.Id =
                   pi.UsuarioId

            LEFT JOIN dbo.Persona p
                ON p.PersonaId =
                   u.PersonaId

            WHERE hc.HorarioAcademicoId =
                  @HorarioAcademicoId

            ORDER BY
                hc.DiaSemana,
                hc.BloqueHorarioId,
                gh.Orden,
                c.Nombre;
            """;

        await using var command =
            new SqlCommand(sql, connection);

        command.Parameters.Add(
            new SqlParameter(
                "@HorarioAcademicoId",
                SqlDbType.BigInt)
            {
                Value = horarioAcademicoId
            });

        var result =
            new List<
                AcademicScheduleEntryReadModel>();

        await using var reader =
            await command.ExecuteReaderAsync(
                cancellationToken);

        while (await reader.ReadAsync(
                   cancellationToken))
        {
            result.Add(
                new AcademicScheduleEntryReadModel(
                    HorarioCursoId:
                        reader.GetInt64(0),

                    DiaSemana:
                        reader.GetByte(1),

                    BloqueHorarioId:
                        reader.GetByte(2),

                    OfertaCursoId:
                        reader.GetInt64(3),

                    CursoCodigo:
                        reader.GetString(4),

                    CursoNombre:
                        reader.GetString(5),

                    GrupoHorarioId:
                        reader.GetByte(6),

                    GrupoCodigo:
                        reader.GetString(7),

                    GrupoNombre:
                        reader.GetString(8),

                    EsGrupoCompleto:
                        reader.GetBoolean(9),

                    DocenteId:
                        reader.IsDBNull(10)
                            ? null
                            : reader.GetInt64(10),

                    DocenteNombre:
                        reader.IsDBNull(11)
                            ? null
                            : reader.GetString(11)));
        }

        return result;
    }
}
