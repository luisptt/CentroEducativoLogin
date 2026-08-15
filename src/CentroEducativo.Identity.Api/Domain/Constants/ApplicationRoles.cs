namespace CentroEducativo.Identity.Api.Domain.Constants;

public static class ApplicationRoles
{
    public const string Administrator = "Administrador";
    public const string Director = "Director";
    public const string Secretary = "Secretaria";
    public const string Teacher = "Maestro";

    public static IReadOnlyCollection<string> All { get; } =
        Array.AsReadOnly(
            new[]
            {
                Administrator,
                Director,
                Secretary,
                Teacher
            });
}