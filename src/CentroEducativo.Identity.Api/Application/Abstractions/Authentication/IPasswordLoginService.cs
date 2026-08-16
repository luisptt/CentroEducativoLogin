using CentroEducativo.Identity.Api.Application.Authentication;

namespace CentroEducativo.Identity.Api.Application.Abstractions.Authentication;

public interface IPasswordLoginService
{
    Task<PasswordLoginResult> BeginAsync(
        PasswordLoginCommand command,
        CancellationToken cancellationToken = default);
}