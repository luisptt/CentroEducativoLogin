using CentroEducativo.Identity.Api.Application.Abstractions.Identity;
using CentroEducativo.Identity.Api.Application.Files;
using CentroEducativo.Identity.Api.Application.Security;
using CentroEducativo.Identity.Api.Application.Users;
using CentroEducativo.Identity.Api.Contracts.Users;
using CentroEducativo.Identity.Api.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace CentroEducativo.Identity.Api.Controllers;

[ApiController]
[Authorize(Roles = ApplicationRoles.Administrator)]
[Route("api/users")]
public sealed class UsersController : ControllerBase
{
    private readonly IUserRegistrationService
        _userRegistrationService;

    public UsersController(
        IUserRegistrationService userRegistrationService)
    {
        _userRegistrationService = userRegistrationService;
    }

    [HttpPost]
    [Consumes("multipart/form-data")]
    [EnableRateLimiting(
        RateLimitPolicyNames.Registration)]
    [RequestSizeLimit(
        FileUploadConstraints.MaximumFileSizeBytes
        + (1024L * 1024L))]
    [ProducesResponseType(
        StatusCodes.Status201Created)]
    [ProducesResponseType(
        typeof(ValidationProblemDetails),
        StatusCodes.Status400BadRequest)]
    [ProducesResponseType(
        typeof(ValidationProblemDetails),
        StatusCodes.Status409Conflict)]
    [ProducesResponseType(
        StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(
        StatusCodes.Status403Forbidden)]
    [ProducesResponseType(
        StatusCodes.Status413PayloadTooLarge)]
    [ProducesResponseType(
        StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> Register(
        [FromForm] RegisterUserRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var command = new RegisterUserCommand(
            Nombres: request.Nombres,
            Apellidos: request.Apellidos,
            UserName: request.UserName,
            PhoneNumber: request.PhoneNumber,
            Password: request.Password,
            PasswordConfirmation:
                request.PasswordConfirmation,
            Role: request.Role,
            Document: request.Document);

        var result =
            await _userRegistrationService.RegisterAsync(
                command,
                cancellationToken);

        SetNoStoreHeaders();

        if (result.Succeeded)
        {
            if (result.UserId is not Guid userId
                || userId == Guid.Empty)
            {
                throw new InvalidOperationException(
                    "El servicio indicó un registro exitoso "
                    + "sin devolver un identificador válido.");
            }

            return StatusCode(
                StatusCodes.Status201Created,
                new
                {
                    userId
                });
        }

        return CreateFailureResponse(result.Errors);
    }

    private IActionResult CreateFailureResponse(
        IReadOnlyCollection<RegistrationError> errors)
    {
        if (errors.Count == 0)
        {
            throw new InvalidOperationException(
                "El servicio indicó un registro fallido "
                + "sin devolver errores.");
        }

        var isUserNameConflict =
            errors.Any(
                error =>
                    string.Equals(
                        error.Code,
                        "UserName.AlreadyExists",
                        StringComparison.Ordinal)
                    || string.Equals(
                        error.Code,
                        "Identity.DuplicateUserName",
                        StringComparison.Ordinal));

        var statusCode = isUserNameConflict
            ? StatusCodes.Status409Conflict
            : StatusCodes.Status400BadRequest;

        var errorDictionary = errors
            .GroupBy(
                error => error.Code,
                StringComparer.Ordinal)
            .ToDictionary(
                group => group.Key,
                group => group
                    .Select(error => error.Description)
                    .Distinct(StringComparer.Ordinal)
                    .ToArray(),
                StringComparer.Ordinal);

        var problemDetails =
            new ValidationProblemDetails(
                errorDictionary)
            {
                Status = statusCode,
                Title = isUserNameConflict
                    ? "El nombre de usuario ya está registrado."
                    : "Los datos del registro no son válidos.",
                Type = isUserNameConflict
                    ? "https://www.rfc-editor.org/rfc/"
                      + "rfc9110.html#name-409-conflict"
                    : "https://www.rfc-editor.org/rfc/"
                      + "rfc9110.html#name-400-bad-request",
                Instance = Request.Path
            };

        problemDetails.Extensions["code"] =
            isUserNameConflict
                ? "Registration.UserNameConflict"
                : "Registration.ValidationFailed";

        problemDetails.Extensions["correlationId"] =
            HttpContext.TraceIdentifier;

        var response = new ObjectResult(problemDetails)
        {
            StatusCode = statusCode
        };

        response.ContentTypes.Add(
            "application/problem+json");

        return response;
    }

    private void SetNoStoreHeaders()
    {
        Response.Headers.CacheControl =
            "no-store, no-cache";

        Response.Headers.Pragma = "no-cache";
    }
}