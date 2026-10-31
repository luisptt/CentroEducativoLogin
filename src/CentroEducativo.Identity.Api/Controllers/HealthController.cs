using System.Diagnostics;
using CentroEducativo.Identity.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CentroEducativo.Identity.Api.Controllers;

[ApiController]
[AllowAnonymous]
[Route("api/health")]
[Produces("application/json")]
public sealed class HealthController : ControllerBase
{
    private readonly ApplicationDbContext _dbContext;
    private readonly IHostEnvironment _environment;
    private readonly ILogger<HealthController> _logger;

    public HealthController(
        ApplicationDbContext dbContext,
        IHostEnvironment environment,
        ILogger<HealthController> logger)
    {
        _dbContext = dbContext;
        _environment = environment;
        _logger = logger;
    }

    [HttpGet]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public IActionResult GetHealth()
    {
        using var process =
            Process.GetCurrentProcess();

        var now =
            DateTimeOffset.UtcNow;

        var startedAtUtc =
            new DateTimeOffset(
                process.StartTime.ToUniversalTime());

        var uptime =
            now - startedAtUtc;

        return Ok(new
        {
            status = "healthy",
            service = "CentroEducativo.Identity.Api",
            timestampUtc = now,
            uptimeSeconds =
                Math.Round(uptime.TotalSeconds),
            workingSetMb =
                Math.Round(
                    process.WorkingSet64
                    / 1024d
                    / 1024d,
                    2),
            environment =
                _environment.EnvironmentName
        });
    }

    [HttpGet("database")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(
        StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> GetDatabaseHealth(
        CancellationToken cancellationToken)
    {
        try
        {
            var canConnect =
                await _dbContext.Database
                    .CanConnectAsync(cancellationToken);

            if (!canConnect)
            {
                return StatusCode(
                    StatusCodes.Status503ServiceUnavailable,
                    new
                    {
                        status = "unhealthy",
                        dependency = "SQL Server"
                    });
            }

            return Ok(new
            {
                status = "healthy",
                dependency = "SQL Server",
                database = "transaccional_db"
            });
        }
        catch (Exception exception)
        {
            _logger.LogError(
                exception,
                "No fue posible conectar con SQL Server.");

            return StatusCode(
                StatusCodes.Status503ServiceUnavailable,
                new
                {
                    status = "unhealthy",
                    dependency = "SQL Server"
                });
        }
    }
}