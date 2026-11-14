
using CentroEducativo.Identity.Api.Application.Abstractions.Authentication;
using CentroEducativo.Identity.Api.Application.Authentication;
using CentroEducativo.Identity.Api.Domain.Entities;
using CentroEducativo.Identity.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace CentroEducativo.Identity.Api.Infrastructure.Security.Jwt;

public sealed class RefreshSessionService
    : IRefreshSessionService
{
    private readonly ApplicationDbContext _db;
    private readonly IAuthenticationTokenService _tokenService;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly TimeProvider _clock;

    public RefreshSessionService(
        ApplicationDbContext db,
        IAuthenticationTokenService tokenService,
        UserManager<ApplicationUser> userManager,
        TimeProvider clock)
    {
        _db = db;
        _tokenService = tokenService;
        _userManager = userManager;
        _clock = clock;
    }
    
    public Task<IssuedTokenPair?> RenewAsync(
        string? refreshToken,
        CancellationToken cancellationToken)
    {
        // Obtener la estrategia de ejecución configurada
        // para SQL Server (incluidos los reintentos).

        var executionStrategy =
            _db.Database.CreateExecutionStrategy();

        // Ejecutar toda la operación transaccional
        // como una sola unidad de trabajo.

        return executionStrategy.ExecuteAsync(
            () => RenewWithinStrategyAsync(
                refreshToken,
                cancellationToken));
    }

    private async Task<IssuedTokenPair?> RenewWithinStrategyAsync(
        string? refreshToken,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(refreshToken)
            || refreshToken.Length > 512)
        {
            return null;
        }

        string hash = _tokenService.HashRefreshToken(
            refreshToken
        );

        var now = _clock.GetUtcNow();

        await using var transaction =
            await _db.Database.BeginTransactionAsync(
                cancellationToken
            );

        var original = await _db.RefreshTokens
            .AsNoTracking()
            .SingleOrDefaultAsync(
                x => x.TokenHash == hash,
                cancellationToken
            );

        if (original is null
            || original.RevokedAtUtc is not null
            || original.ExpiresAtUtc <= now)
        {
            return null;
        }

        var user = await _db.Users
            .SingleOrDefaultAsync(
                x => x.Id == original.UserId,
                cancellationToken
            );

        if (user is null
            || !user.Activo
            || !user.TwoFactorEnabled
            || (user.LockoutEnd.HasValue
                && user.LockoutEnd.Value > now))
        {
            return null;
        }

        var roles = await _userManager.GetRolesAsync(user);

        if (roles.Count == 0)
        {
            return null;
        }

        // Emitir credenciales nuevas utilizando
        // el servicio JWT existente.
        var nuevosTokens = _tokenService.Issue(
            user,
            roles,
            mfaVerified: true
        );

        // Actualización condicional:
        // solamente una solicitud puede rotar
        // exitosamente el mismo token.
        var modificados = await _db.RefreshTokens
            .Where(x =>
                x.Id == original.Id
                && x.RevokedAtUtc == null
                && x.ExpiresAtUtc > now)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(
                        x => x.RevokedAtUtc,
                        now
                    )
                    .SetProperty(
                        x => x.ReplacedByTokenId,
                        nuevosTokens.RefreshTokenId
                    )
                    .SetProperty(
                        x => x.RevocationReason,
                        "Rotacion de sesion"
                    ),
                cancellationToken
            );

        if (modificados != 1)
        {
            await transaction.RollbackAsync(
                cancellationToken
            );

            return null;
        }

        // Persistir el nuevo Refresh Token.
        await _db.SaveChangesAsync(cancellationToken);

        await transaction.CommitAsync(
            cancellationToken
        );

        return nuevosTokens;
    }

    public async Task RevokeAsync(
        string? refreshToken,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(refreshToken)
            || refreshToken.Length > 512)
        {
            return;
        }

        string hash = _tokenService.HashRefreshToken(
            refreshToken
        );

        var now = _clock.GetUtcNow();

        await _db.RefreshTokens
            .Where(x =>
                x.TokenHash == hash
                && x.RevokedAtUtc == null)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(
                        x => x.RevokedAtUtc,
                        now
                    )
                    .SetProperty(
                        x => x.RevocationReason,
                        "Cierre de sesion"
                    ),
                cancellationToken
            );
    }
}
