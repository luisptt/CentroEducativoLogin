using CentroEducativo.Identity.Api.Application.Files;
using Microsoft.AspNetCore.Http;

namespace CentroEducativo.Identity.Api.Application.Abstractions.Files;

public interface IFileStorageService
{
    Task<StoredFileResult> StoreAsync(
        IFormFile file,
        string normalizedExtension,
        CancellationToken cancellationToken = default);

    Task DeleteIfExistsAsync(
        string storageKey,
        CancellationToken cancellationToken = default);
}