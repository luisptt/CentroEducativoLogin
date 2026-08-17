namespace CentroEducativo.Identity.Api.Infrastructure.Identity;

public sealed class BootstrapAdministratorOptions
{
    public const string SectionName =
        "BootstrapAdministrator";

    public bool Enabled { get; set; }

    public string UserName { get; set; } =
        string.Empty;

    public string Password { get; set; } =
        string.Empty;

    public string Nombres { get; set; } =
        string.Empty;

    public string Apellidos { get; set; } =
        string.Empty;

    public string PhoneNumber { get; set; } =
        string.Empty;
}