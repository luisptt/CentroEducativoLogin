
using CentroEducativo.Identity.Api.Application.Authentication;

namespace CentroEducativo.Identity.Api.Application.Abstractions.Authentication;

public interface IRefreshSessionService
{
    Task<IssuedTokenPair?> RenewAsync(
        string? refreshToken,
        CancellationToken cancellationToken);

    Task RevokeAsync(
        string? refreshToken,
        CancellationToken cancellationToken);
}
