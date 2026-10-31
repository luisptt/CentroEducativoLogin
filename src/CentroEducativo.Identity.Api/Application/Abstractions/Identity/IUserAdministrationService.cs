using CentroEducativo.Identity.Api.Application.Users;

namespace CentroEducativo.Identity.Api.Application.Abstractions.Identity;

public interface IUserAdministrationService
{
    Task<DeactivateUserResult> DeactivateAsync(
        DeactivateUserCommand command,
        CancellationToken cancellationToken = default);
}
