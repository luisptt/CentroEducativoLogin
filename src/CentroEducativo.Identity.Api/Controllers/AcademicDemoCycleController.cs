using System.Security.Claims;
using CentroEducativo.Identity.Api.Application.Abstractions.Academic;
using CentroEducativo.Identity.Api.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CentroEducativo.Identity.Api.Controllers;

public sealed record AcademicDemoCycleRequest(
    string Confirmation);

[ApiController]
[Authorize(Roles = ApplicationRoles.Administrator)]
[Route("api/academic/demo-cycle")]
public sealed class AcademicDemoCycleController : ControllerBase
{
    private readonly IAcademicDemoCycleSwitchService _service;
    private readonly IHostEnvironment _environment;
    private readonly IConfiguration _configuration;

    public AcademicDemoCycleController(
        IAcademicDemoCycleSwitchService service,
        IHostEnvironment environment,
        IConfiguration configuration)
    {
        _service = service;
        _environment = environment;
        _configuration = configuration;
    }

    [HttpPost("activate-2027")]
    public Task<IActionResult> Activate2027(
        [FromBody] AcademicDemoCycleRequest? request,
        CancellationToken cancellationToken)
    {
        return ExecuteAsync(
            true,
            request,
            cancellationToken);
    }

    [HttpPost("restore-2026")]
    public Task<IActionResult> Restore2026(
        [FromBody] AcademicDemoCycleRequest? request,
        CancellationToken cancellationToken)
    {
        return ExecuteAsync(
            false,
            request,
            cancellationToken);
    }

    private async Task<IActionResult> ExecuteAsync(
        bool activate2027,
        AcademicDemoCycleRequest? request,
        CancellationToken cancellationToken)
    {
        // Bloquear esta funcionalidad en produccion.
        // Ademas requiere habilitacion explicita.

        if (!_environment.IsDevelopment()
            || !_configuration.GetValue<bool>(
                "AcademicDemo:EnableCycle2027"))
        {
            return NotFound(new
            {
                code = "Demo.Disabled",
                message =
                    "La activacion excepcional no esta habilitada."
            });
        }

        // Solo se autoriza activar 2027 anticipadamente
        // durante el anio 2026.
        // Restaurar 2026 permanece disponible si
        // la demostracion se prolonga.

        if (activate2027 && DateTime.UtcNow.Year != 2026)
        {
            return Conflict(new
            {
                code = "Demo.InvalidYear",
                message =
                    "Esta excepcion solo esta autorizada en 2026."
            });
        }

        if (!User.HasClaim("amr", "mfa"))
        {
            return Forbid();
        }

        string? userText =
            User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? User.FindFirstValue("sub");

        if (!Guid.TryParse(userText, out var actorId))
        {
            return Unauthorized();
        }

        string expectedConfirmation = activate2027
            ? "ACTIVAR-2027-DEMO"
            : "RESTAURAR-2026";

        if (request?.Confirmation != expectedConfirmation)
        {
            return BadRequest(new
            {
                code = "Demo.ConfirmationRequired",
                message =
                    "La confirmacion proporcionada no es valida."
            });
        }

        var result = await _service.SwitchAsync(
            activate2027,
            actorId,
            cancellationToken);

        if (!result.Succeeded)
        {
            return Conflict(new
            {
                code = result.ErrorCode,
                message = result.ErrorMessage
            });
        }

        return Ok(new
        {
            changed = result.Changed,
            activeYear = result.ActiveYear,
            demoMode = true
        });
    }
}