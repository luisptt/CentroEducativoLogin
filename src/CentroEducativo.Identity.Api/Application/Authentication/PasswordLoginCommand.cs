namespace CentroEducativo.Identity.Api.Application.Authentication;

public sealed record PasswordLoginCommand(
    string? UserName,
    string? Password);