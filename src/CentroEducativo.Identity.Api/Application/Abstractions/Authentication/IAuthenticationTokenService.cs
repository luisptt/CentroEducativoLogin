using CentroEducativo.Identity.Api.Application.Authentication;
using CentroEducativo.Identity.Api.Domain.Entities;

namespace CentroEducativo.Identity.Api.Application.Abstractions.Authentication;

public interface IAuthenticationTokenService
{
    IssuedTokenPair Issue(
        ApplicationUser user,
        IEnumerable<string> roles,
        bool mfaVerified);

    string HashRefreshToken(string refreshToken);
}