using System.Data;
using System.Security.Claims;
using CentroEducativo.Identity.Api.Domain.Constants;
using CentroEducativo.Identity.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace CentroEducativo.Identity.Api.Controllers;

[ApiController]
[Route("api/planificaciones")]
public sealed class PlanificacionesConsultaController(ApplicationDbContext db) : ControllerBase
{
    [HttpGet("mis-asignaciones")]
    [Authorize(Roles = ApplicationRoles.Teacher)]
    public async Task<IActionResult> MisAsignaciones(CancellationToken ct)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? User.FindFirstValue("sub"), out var actor))
            return Unauthorized();

        const string sql = """
            SELECT ad.AsignacionDocenteCursoId, ad.OfertaCursoId, pa.PeriodoAcademicoId,
                   pa.Numero, pa.Nombre, pa.FechaInicio, pa.FechaFin,
                   v.PlanificacionVersionId, v.NumeroVersion, v.Estado, d.OriginalFileName,
                   r.Observacion
            FROM dbo.AsignacionDocenteCurso AS ad
            JOIN dbo.PersonalInstitucional AS pi ON pi.PersonalId = ad.DocenteId
            JOIN dbo.OfertaCurso AS oc ON oc.OfertaCursoId = ad.OfertaCursoId
            JOIN dbo.GradoSeccionCiclo AS g ON g.GradoSeccionCicloId = oc.GradoSeccionCicloId
            JOIN dbo.PeriodoAcademico AS pa ON pa.CicloEscolarId = g.CicloEscolarId
            LEFT JOIN dbo.Planificacion AS p
                ON p.AsignacionDocenteCursoId = ad.AsignacionDocenteCursoId
               AND p.PeriodoAcademicoId = pa.PeriodoAcademicoId
            OUTER APPLY (
                SELECT TOP (1) pv.PlanificacionVersionId, pv.NumeroVersion,
                       pv.Estado, pv.DocumentoUsuarioId
                FROM dbo.PlanificacionVersion AS pv
                WHERE pv.PlanificacionId = p.PlanificacionId
                ORDER BY pv.NumeroVersion DESC
            ) AS v
            LEFT JOIN dbo.DocumentosUsuario AS d ON d.Id = v.DocumentoUsuarioId
            LEFT JOIN dbo.RevisionPlanificacion AS r
                ON r.PlanificacionVersionId = v.PlanificacionVersionId
            WHERE pi.UsuarioId = @Actor AND pi.Activo = 1 AND pa.Activo = 1
              AND ad.VigenteDesde <= pa.FechaFin
              AND (ad.VigenteHasta IS NULL OR ad.VigenteHasta >= pa.FechaInicio)
            ORDER BY pa.FechaInicio DESC, ad.OfertaCursoId, ad.AsignacionDocenteCursoId;
            """;

        return Ok(await Consultar(sql, actor, row => new
        {
            asignacionId = row.GetInt64(0),
            ofertaCursoId = row.GetInt64(1),
            periodoId = row.GetInt16(2),
            bimestre = row.GetByte(3),
            nombreBimestre = row.GetString(4),
            fechaInicio = DateOnly.FromDateTime(row.GetDateTime(5)),
            fechaFin = DateOnly.FromDateTime(row.GetDateTime(6)),
            planificacionVersionId = row.IsDBNull(7) ? (long?)null : row.GetInt64(7),
            numeroVersion = row.IsDBNull(8) ? (int?)null : row.GetInt32(8),
            estado = Texto(row, 9),
            archivo = Texto(row, 10),
            observacion = Texto(row, 11)
        }, ct));
    }

    [HttpGet("bandeja")]
    [Authorize(Roles = ApplicationRoles.Director)]
    public async Task<IActionResult> Bandeja(CancellationToken ct)
    {
        const string sql = """
            SELECT v.PlanificacionVersionId, v.NumeroVersion, v.Estado,
                   u.UserName, ad.OfertaCursoId, pa.Nombre,
                   pa.FechaInicio, pa.FechaFin, d.OriginalFileName, r.Observacion
            FROM dbo.PlanificacionVersion AS v
            JOIN dbo.Planificacion AS p ON p.PlanificacionId = v.PlanificacionId
            JOIN dbo.AsignacionDocenteCurso AS ad
                ON ad.AsignacionDocenteCursoId = p.AsignacionDocenteCursoId
            JOIN dbo.PeriodoAcademico AS pa ON pa.PeriodoAcademicoId = p.PeriodoAcademicoId
            JOIN dbo.DocumentosUsuario AS d ON d.Id = v.DocumentoUsuarioId
            JOIN dbo.Usuarios AS u ON u.Id = d.UserId
            LEFT JOIN dbo.RevisionPlanificacion AS r
                ON r.PlanificacionVersionId = v.PlanificacionVersionId
            WHERE v.EnviadoEnUtc IS NOT NULL
            ORDER BY CASE WHEN v.Estado = 'PENDIENTE_APROBACION' THEN 0 ELSE 1 END,
                     v.EnviadoEnUtc DESC, v.PlanificacionVersionId DESC;
            """;

        return Ok(await Consultar(sql, null, row => new
        {
            planificacionVersionId = row.GetInt64(0),
            numeroVersion = row.GetInt32(1),
            estado = row.GetString(2),
            docente = row.GetString(3),
            ofertaCursoId = row.GetInt64(4),
            nombreBimestre = row.GetString(5),
            fechaInicio = DateOnly.FromDateTime(row.GetDateTime(6)),
            fechaFin = DateOnly.FromDateTime(row.GetDateTime(7)),
            archivo = row.GetString(8),
            observacion = Texto(row, 9)
        }, ct));
    }

    private async Task<List<object>> Consultar(
        string sql, Guid? actor, Func<SqlDataReader, object> mapear, CancellationToken ct)
    {
        await db.Database.OpenConnectionAsync(ct);
        try
        {
            var connection = (SqlConnection)db.Database.GetDbConnection();
            await using var command = connection.CreateCommand();
            command.CommandText = sql;
            if (actor.HasValue)
                command.Parameters.Add("@Actor", SqlDbType.UniqueIdentifier).Value = actor.Value;

            await using var reader = await command.ExecuteReaderAsync(ct);
            var rows = new List<object>();
            while (await reader.ReadAsync(ct))
                rows.Add(mapear(reader));

            return rows;
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }

    private static string? Texto(SqlDataReader row, int index) =>
        row.IsDBNull(index) ? null : row.GetString(index);
}
