namespace CentroEducativo.Identity.Api.Infrastructure.Files;

public sealed class FileStorageOptions
{
    public const string SectionName = "FileStorage";

    public string RootPath { get; set; } =
        "App_Data/UserDocuments";

    public int BufferSize { get; set; } = 81920;
}