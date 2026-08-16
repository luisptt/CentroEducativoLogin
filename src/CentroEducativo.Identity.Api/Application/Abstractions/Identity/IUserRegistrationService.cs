using CentroEducativo.Identity.Api.Application.Users;

namespace CentroEducativo.Identity.Api.Application.Abstractions.Identity;

public interface IUserRegistrationService
{
    Task<RegisterUserResult> RegisterAsync(
        RegisterUserCommand command,
        CancellationToken cancellationToken = default);
}