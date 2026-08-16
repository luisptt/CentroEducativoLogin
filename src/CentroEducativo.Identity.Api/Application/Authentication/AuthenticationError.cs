namespace CentroEducativo.Identity.Api.Application.Authentication;

public sealed record AuthenticationError(
    string Code,
    string Description);