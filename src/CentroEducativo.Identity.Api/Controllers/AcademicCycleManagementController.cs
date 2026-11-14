using System.Security.Claims;
using CentroEducativo.Identity.Api.Application.Abstractions.Academic;
using CentroEducativo.Identity.Api.Application.Academic;
using CentroEducativo.Identity.Api.Contracts.Academic;
using CentroEducativo.Identity.Api.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CentroEducativo.Identity.Api.Controllers;

[ApiController]
[Authorize(Roles = ApplicationRoles.Director)]
[Route("api/academic/cycle-management")]
public sealed class AcademicCycleManagementController
    : ControllerBase
{
    private readonly IAcademicReadService
        _academicReadService;

    private readonly IAcademicCycleManagementService
        _cycleManagementService;

    public AcademicCycleManagementController(
        IAcademicReadService academicReadService,
        IAcademicCycleManagementService cycleManagementService)
    {
        _academicReadService = academicReadService;
        _cycleManagementService = cycleManagementService;
    }

    [HttpGet]
    public async Task<IActionResult> GetCycles(
        CancellationToken cancellationToken)
    {
        if (!User.HasClaim("amr", "mfa"))
        {
            return Forbid();
        }

        var cycles = await _academicReadService
            .GetCyclesAsync(cancellationToken);

        return Ok(cycles);
    }

    [HttpPost]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CreateCycle(
        [FromBody] CreateAcademicCycleRequest? request,
        CancellationToken cancellationToken)
    {
        if (!User.HasClaim("amr", "mfa"))
        {
            return Forbid();
        }

        var userIdText =
            User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? User.FindFirstValue("sub");

        if (!Guid.TryParse(
            userIdText,
            out var actorUserId))
        {
            return Unauthorized();
        }

        if (request is null)
        {
            return BadRequest(new
            {
                code = "Cycle.InvalidRequest",
                message = "Debe proporcionar los datos del ciclo."
            });
        }

        var result = await _cycleManagementService
            .CreateAsync(
                new CreateAcademicCycleCommand(
                    request.Anio,
                    request.FechaInicio,
                    request.FechaFin,
                    actorUserId),
                cancellationToken);

        if (!result.Succeeded)
        {
            var error = new
            {
                code = result.ErrorCode,
                message = result.ErrorMessage
            };

            return result.ErrorCode == "Cycle.AlreadyExists"
                ? Conflict(error)
                : BadRequest(error);
        }

        return StatusCode(
            StatusCodes.Status201Created,
            result.Cycle);
    }
}
