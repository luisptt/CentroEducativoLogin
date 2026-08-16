using CentroEducativo.Identity.Api.Application.Files;
using Microsoft.AspNetCore.Http;

namespace CentroEducativo.Identity.Api.Application.Abstractions.Files;

public interface IFileValidationService
{
    Task<FileValidationResult> ValidateAsync(
        IFormFile? file,
        CancellationToken cancellationToken = default);
}