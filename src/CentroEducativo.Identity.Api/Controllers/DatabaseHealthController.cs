using CentroEducativo.Identity.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CentroEducativo.Identity.Api.Controllers;

[ApiController]
[AllowAnonymous]
[Route("api/health/database")]
public sealed class DatabaseHealthController : ControllerBase
{
    private readonly ApplicationDbContext _dbContext;
    private readonly ILogger<DatabaseHealthController> _logger;

    public DatabaseHealthController(
        ApplicationDbContext dbContext,
        ILogger<DatabaseHealthController> logger)
    {
        _dbContext = dbContext;
        _logger = logger;
    }

    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken cancellationToken)
    {
        try
        {
            var canConnect =
                await _dbContext.Database.CanConnectAsync(cancellationToken);

            if (!canConnect)
            {
                return StatusCode(
                    StatusCodes.Status503ServiceUnavailable,
                    new { status = "unhealthy" });
            }

            return Ok(new
            {
                status = "healthy",
                motor = "SQL Server",
                baseDatos = "transaccional_db"
            });
        }
        catch (Exception exception)
        {
            _logger.LogError(
                exception,
                "No fue posible conectar con SQL Server.");

            return StatusCode(
                StatusCodes.Status503ServiceUnavailable,
                new { status = "unhealthy" });
        }
    }
}