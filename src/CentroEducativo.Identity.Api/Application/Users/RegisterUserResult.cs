namespace CentroEducativo.Identity.Api.Application.Users;

public sealed record RegisterUserResult(
    bool Succeeded,
    Guid? UserId,
    IReadOnlyCollection<RegistrationError> Errors)
{
    public static RegisterUserResult Success(Guid userId)
    {
        if (userId == Guid.Empty)
        {
            throw new ArgumentException(
                "El identificador no puede estar vacío.",
                nameof(userId));
        }

        return new RegisterUserResult(
            true,
            userId,
            Array.Empty<RegistrationError>());
    }

    public static RegisterUserResult Failure(
        params RegistrationError[] errors)
    {
        ArgumentNullException.ThrowIfNull(errors);

        if (errors.Length == 0)
        {
            throw new ArgumentException(
                "Debe proporcionarse al menos un error.",
                nameof(errors));
        }

        return new RegisterUserResult(
            false,
            null,
            Array.AsReadOnly(errors.ToArray()));
    }
}