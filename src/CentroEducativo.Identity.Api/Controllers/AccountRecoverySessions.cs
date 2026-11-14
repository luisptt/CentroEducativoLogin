using CentroEducativo.Identity.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CentroEducativo.Identity.Api.Controllers;

internal static class AccountRecoverySessions
{
    internal static async Task RevokeAsync(ApplicationDbContext db, Guid userId, string reason, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        await db.RefreshTokens.Where(t => t.UserId == userId && t.RevokedAtUtc == null)
            .ExecuteUpdateAsync(set => set
                .SetProperty(t => t.RevokedAtUtc, now)
                .SetProperty(t => t.RevocationReason, reason), ct);
        await db.MfaChallenges.Where(c => c.UserId == userId && c.ConsumedAtUtc == null && c.RevokedAtUtc == null)
            .ExecuteUpdateAsync(set => set.SetProperty(c => c.RevokedAtUtc,
                c => c.CreatedAtUtc > now ? c.CreatedAtUtc : now), ct);
    }
}
