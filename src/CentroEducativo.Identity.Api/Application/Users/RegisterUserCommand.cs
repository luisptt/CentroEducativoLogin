using Microsoft.AspNetCore.Http;

namespace CentroEducativo.Identity.Api.Application.Users;

public sealed record RegisterUserCommand(
    string Nombres,
    string Apellidos,
    string UserName,
    string PhoneNumber,
    string Password,
    string PasswordConfirmation,
    string Role,
    IFormFile? Document,
    string? Email = null);