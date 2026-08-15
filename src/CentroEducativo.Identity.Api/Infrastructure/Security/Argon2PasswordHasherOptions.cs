namespace CentroEducativo.Identity.Api.Infrastructure.Security;

public sealed class Argon2PasswordHasherOptions
{
    public int MemorySizeKiB { get; set; } = 19 * 1024;
    public int Iterations { get; set; } = 2;
    public int DegreeOfParallelism { get; set; } = 1;
    public int SaltSize { get; set; } = 16;
    public int HashSize { get; set; } = 32;
}