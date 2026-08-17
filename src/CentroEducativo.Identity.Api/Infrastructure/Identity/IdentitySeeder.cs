using CentroEducativo.Identity.Api.Application.Abstractions.Auditing;
using CentroEducativo.Identity.Api.Application.Abstractions.Identity;
using CentroEducativo.Identity.Api.Application.Auditing;
using CentroEducativo.Identity.Api.Domain.Constants;
using CentroEducativo.Identity.Api.Domain.Entities;
using CentroEducativo.Identity.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Options;

namespace CentroEducativo.Identity.Api.Infrastructure.Identity;

public sealed class IdentitySeeder : IIdentitySeeder
{
    private readonly RoleManager<IdentityRole<Guid>>
        _roleManager;

    private readonly UserManager<ApplicationUser>
        _userManager;

    private readonly ApplicationDbContext
        _dbContext;

    private readonly IAuditOutboxService
        _auditOutboxService;

    private readonly BootstrapAdministratorOptions
        _administratorOptions;

    private readonly TimeProvider
        _timeProvider;

    private readonly ILogger<IdentitySeeder>
        _logger;

    public IdentitySeeder(
        RoleManager<IdentityRole<Guid>> roleManager,
        UserManager<ApplicationUser> userManager,
        ApplicationDbContext dbContext,
        IAuditOutboxService auditOutboxService,
        IOptions<BootstrapAdministratorOptions>
            administratorOptions,
        TimeProvider timeProvider,
        ILogger<IdentitySeeder> logger)
    {
        _roleManager = roleManager;
        _userManager = userManager;
        _dbContext = dbContext;
        _auditOutboxService = auditOutboxService;
        _administratorOptions =
            administratorOptions.Value;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task SeedAsync(
        CancellationToken cancellationToken = default)
    {
        await SeedRolesAsync(cancellationToken);

        if (!_administratorOptions.Enabled)
        {
            _logger.LogDebug(
                "La creación del administrador "
                + "inicial está deshabilitada.");

            return;
        }

        await SeedInitialAdministratorAsync(
            cancellationToken);
    }

    private async Task SeedRolesAsync(
        CancellationToken cancellationToken)
    {
        foreach (var roleName in ApplicationRoles.All)
        {
            cancellationToken
                .ThrowIfCancellationRequested();

            if (await _roleManager
                    .RoleExistsAsync(roleName))
            {
                continue;
            }

            var result =
                await _roleManager.CreateAsync(
                    new IdentityRole<Guid>(
                        roleName));

            if (result.Succeeded)
            {
                _logger.LogInformation(
                    "Rol de aplicación creado: "
                    + "{RoleName}",
                    roleName);

                continue;
            }

            // Protege contra dos instancias intentando
            // crear el mismo rol simultáneamente.
            if (await _roleManager
                    .RoleExistsAsync(roleName))
            {
                continue;
            }

            throw CreateIdentityException(
                "crear el rol de aplicación",
                result);
        }
    }

    private async Task SeedInitialAdministratorAsync(
        CancellationToken cancellationToken)
    {
        var executionStrategy =
            _dbContext.Database
                .CreateExecutionStrategy();

        await executionStrategy.ExecuteAsync(
            async () =>
            {
                cancellationToken
                    .ThrowIfCancellationRequested();

                _dbContext.ChangeTracker.Clear();

                await using var transaction =
                    await _dbContext.Database
                        .BeginTransactionAsync(
                            cancellationToken);

                try
                {
                    var administrator =
                        await CreateAdministratorIfRequiredAsync(
                            cancellationToken);

                    if (administrator is not null)
                    {
                        _auditOutboxService.Enqueue(
                            new AuditEvent(
                                EventType:
                                    "AdministradorInicialCreado",
                                AggregateType:
                                    "Usuario",
                                AggregateId:
                                    administrator.Id.ToString(),
                                WasSuccessful:
                                    true,
                                Before:
                                    null,
                                After:
                                    new
                                    {
                                        administrator.Id,
                                        administrator.UserName,
                                        administrator.Nombres,
                                        administrator.Apellidos,
                                        administrator.PhoneNumber,
                                        Role =
                                            ApplicationRoles
                                                .Administrator,
                                        Bootstrap = true
                                    }));

                        await _dbContext.SaveChangesAsync(
                            cancellationToken);
                    }

                    await transaction.CommitAsync(
                        cancellationToken);

                    if (administrator is not null)
                    {
                        _logger.LogInformation(
                            "El administrador inicial "
                            + "fue creado correctamente.");
                    }
                }
                catch
                {
                    await TryRollbackAsync(transaction);

                    _dbContext.ChangeTracker.Clear();

                    throw;
                }
            });
    }

    private async Task<ApplicationUser?>
        CreateAdministratorIfRequiredAsync(
            CancellationToken cancellationToken)
    {
        var administrators =
            await _userManager.GetUsersInRoleAsync(
                ApplicationRoles.Administrator);

        if (administrators.Count > 0)
        {
            _logger.LogDebug(
                "La creación inicial fue omitida "
                + "porque ya existe un administrador.");

            return null;
        }

        cancellationToken.ThrowIfCancellationRequested();

        var userName =
            _administratorOptions.UserName.Trim();

        var existingUser =
            await _userManager.FindByNameAsync(
                userName);

        if (existingUser is not null)
        {
            throw new InvalidOperationException(
                "El nombre configurado para el "
                + "administrador inicial ya pertenece "
                + "a otra cuenta. No se asignó ningún "
                + "privilegio automáticamente.");
        }

        var administrator = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = userName,
            Nombres =
                _administratorOptions.Nombres.Trim(),
            Apellidos =
                _administratorOptions.Apellidos.Trim(),
            PhoneNumber =
                _administratorOptions.PhoneNumber.Trim(),
            Activo = true,
            LockoutEnabled = true,
            TwoFactorEnabled = false,
            CreadoEnUtc =
                _timeProvider.GetUtcNow()
        };

        var createResult =
            await _userManager.CreateAsync(
                administrator,
                _administratorOptions.Password);

        if (!createResult.Succeeded)
        {
            throw CreateIdentityException(
                "crear el administrador inicial",
                createResult);
        }

        cancellationToken.ThrowIfCancellationRequested();

        var roleResult =
            await _userManager.AddToRoleAsync(
                administrator,
                ApplicationRoles.Administrator);

        if (!roleResult.Succeeded)
        {
            throw CreateIdentityException(
                "asignar el rol del administrador inicial",
                roleResult);
        }

        return administrator;
    }

    private async Task TryRollbackAsync(
        IDbContextTransaction transaction)
    {
        try
        {
            await transaction.RollbackAsync(
                CancellationToken.None);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(
                exception,
                "No fue posible confirmar el rollback "
                + "del administrador inicial.");
        }
    }

    private static InvalidOperationException
        CreateIdentityException(
            string operation,
            IdentityResult identityResult)
    {
        var errors = string.Join(
            "; ",
            identityResult.Errors.Select(
                error =>
                    $"{error.Code}: "
                    + error.Description));

        if (string.IsNullOrWhiteSpace(errors))
        {
            errors =
                "Identity no devolvió información "
                + "adicional.";
        }

        return new InvalidOperationException(
            $"No fue posible {operation}. {errors}");
    }
}