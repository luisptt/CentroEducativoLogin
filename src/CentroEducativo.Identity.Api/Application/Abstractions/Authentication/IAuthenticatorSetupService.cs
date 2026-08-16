using CentroEducativo.Identity.Api.Application.Authentication;

namespace CentroEducativo.Identity.Api.Application.Abstractions.Authentication;

public interface IAuthenticatorSetupService
{
    Task<AuthenticatorSetupResult> PrepareAsync(
        AuthenticatorSetupCommand command,
        CancellationToken cancellationToken = default);
}