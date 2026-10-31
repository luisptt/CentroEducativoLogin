using CentroEducativo.Identity.Api.Domain.Constants;
using CentroEducativo.Identity.Api.Infrastructure.Persistence;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CentroEducativo.Identity.Api.Controllers;

[ApiController]
[Route("api/users")]
[Authorize(Roles = ApplicationRoles.Administrator)]
public sealed class UserDirectoryController : ControllerBase{
    private readonly ApplicationDbContext _db;

    public UserDirectoryController(
        ApplicationDbContext db)
    {
        _db = db;
    }

    [HttpGet]
    public async Task<IActionResult> GetUsers(
        CancellationToken cancellationToken)
    {
        // Solo permitir sesiones MFA.
        if (!User.HasClaim("amr", "mfa"))
        {
            return Forbid();
        }

        Response.Headers.CacheControl =
            "no-store, no-cache";

        // Consulta de usuarios: no modifica registros.
        var usuarios = await _db.Users
            .AsNoTracking()
            .OrderBy(x => x.UserName)
            .Select(x => new
            {
                x.Id,
                x.UserName,
                x.Nombres,
                x.Apellidos,
                x.Email,
                x.EmailConfirmed,
                x.Activo,
                x.TwoFactorEnabled
            })
            .ToListAsync(cancellationToken);

        // Consultar asignaciones de roles de Identity.
        var asignaciones = await (
            from ur in _db.UserRoles.AsNoTracking()
            join rol in _db.Roles.AsNoTracking()
                on ur.RoleId equals rol.Id
            select new
            {
                ur.UserId,
                Rol = rol.Name
            }
        ).ToListAsync(cancellationToken);

        var rolesPorUsuario = asignaciones
            .ToLookup(
                x => x.UserId,
                x => x.Rol ?? string.Empty
            );

        var resultado = usuarios.Select(x => new
        {
            id = x.Id,
            userName = x.UserName ?? string.Empty,
            nombres = x.Nombres,
            apellidos = x.Apellidos,
            email = x.Email,
            emailConfirmed = x.EmailConfirmed,
            activo = x.Activo,
            mfaConfigurado = x.TwoFactorEnabled,
            roles = rolesPorUsuario[x.Id]
                .Where(rol =>
                    !string.IsNullOrWhiteSpace(rol))
                .Distinct()
                .OrderBy(rol => rol)
                .ToArray()
        }).ToArray();

        return Ok(resultado);
    }
}