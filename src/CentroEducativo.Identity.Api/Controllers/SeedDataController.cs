using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using CentroEducativo.Identity.Api.Application.StressTesting;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CentroEducativo.Identity.Api.Controllers;

[ApiController]
[Route("api/seed-data")]
[Authorize(Policy = "StressTestAdministrator")]
[Produces("application/json")]
public sealed class SeedDataController : ControllerBase
{
    private readonly ISeedDataService _seedDataService;
    private readonly ILogger<SeedDataController> _logger;

    public SeedDataController(
        ISeedDataService seedDataService,
        ILogger<SeedDataController> logger)
    {
        _seedDataService = seedDataService;
        _logger = logger;
    }

    [HttpPost]
    [ProducesResponseType(
        typeof(SeedDataResult),
        StatusCodes.Status200OK)]
    [ProducesResponseType(
        typeof(ProblemDetails),
        StatusCodes.Status400BadRequest)]
    [ProducesResponseType(
        typeof(ProblemDetails),
        StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(
        typeof(ProblemDetails),
        StatusCodes.Status403Forbidden)]
    [ProducesResponseType(
        typeof(ProblemDetails),
        StatusCodes.Status409Conflict)]
    public async Task<ActionResult<SeedDataResult>> ExecuteAsync(
        [FromQuery] string mode = "rollback",
        CancellationToken cancellationToken = default)
    {
        if (!Enum.TryParse<SeedExecutionMode>(
                mode,
                ignoreCase: true,
                out var executionMode))
        {
            return BadRequest(
                CreateProblem(
                    StatusCodes.Status400BadRequest,
                    "Modo de ejecución inválido.",
                    "Use mode=rollback o mode=commit.",
                    "SeedData.InvalidMode"));
        }

        var subject =
            User.FindFirstValue(
                JwtRegisteredClaimNames.Sub);

        if (!Guid.TryParse(subject, out var actorUserId))
        {
            return Unauthorized(
                CreateProblem(
                    StatusCodes.Status401Unauthorized,
                    "Token de acceso inválido.",
                    "El token no contiene un identificador de usuario válido.",
                    "SeedData.InvalidSubject"));
        }

        try
        {
            var result =
                await _seedDataService.ExecuteAsync(
                    actorUserId,
                    executionMode,
                    cancellationToken);

            return Ok(result);
        }
        catch (InvalidOperationException exception)
        {
            _logger.LogWarning(
                exception,
                "El stress test fue rechazado. CorrelationId: {CorrelationId}.",
                HttpContext.TraceIdentifier);

            return Conflict(
                CreateProblem(
                    StatusCodes.Status409Conflict,
                    "No fue posible iniciar el stress test.",
                    exception.Message,
                    "SeedData.PreconditionFailed"));
        }
    }

    private ProblemDetails CreateProblem(
        int status,
        string title,
        string detail,
        string code)
    {
        var problem = new ProblemDetails
        {
            Status = status,
            Title = title,
            Detail = detail
        };

        problem.Extensions["code"] = code;
        problem.Extensions["correlationId"] =
            HttpContext.TraceIdentifier;

        return problem;
    }
}
