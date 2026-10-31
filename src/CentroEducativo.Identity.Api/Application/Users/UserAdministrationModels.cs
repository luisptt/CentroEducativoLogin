namespace CentroEducativo.Identity.Api.Application.Users;

public sealed record DeactivateUserCommand(
    Guid UsuarioId,
    Guid ActorUserId,
    string ActorUserName,
    string ActorRole,
    string CorrelationId);

public sealed record DeactivatedUserReadModel(
    Guid UsuarioId,
    string UserName,
    bool Activo,
    int TokensRenovacionRevocados,
    string CorrelationId);

public sealed record UserAdministrationError(
    string Code,
    string Description);

public sealed record DeactivateUserResult(
    bool Succeeded,
    DeactivatedUserReadModel? User,
    IReadOnlyCollection<UserAdministrationError> Errors)
{
    public static DeactivateUserResult Success(
        DeactivatedUserReadModel user)
        => new(
            true,
            user,
            Array.Empty<UserAdministrationError>());

    public static DeactivateUserResult Failure(
        string code,
        string description)
        => new(
            false,
            null,
            new[]
            {
                new UserAdministrationError(
                    code,
                    description)
            });
}
