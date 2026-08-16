namespace CentroEducativo.Identity.Api.Application.Users;

public sealed record RegistrationError(
    string Code,
    string Description);