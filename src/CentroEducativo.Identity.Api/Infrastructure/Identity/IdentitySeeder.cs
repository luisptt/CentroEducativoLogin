using CentroEducativo.Identity.Api.Application.Abstractions.Identity;
using CentroEducativo.Identity.Api.Domain.Constants;
using Microsoft.AspNetCore.Identity;

namespace CentroEducativo.Identity.Api.Infrastructure.Identity;

public sealed class IdentitySeeder : IIdentitySeeder
{
    private readonly RoleManager<IdentityRole<Guid>> _roleManager;
    private readonly ILogger<IdentitySeeder> _logger;

    public IdentitySeeder(
        RoleManager<IdentityRole<Guid>> roleManager,
        ILogger<IdentitySeeder> logger)
    {
        _roleManager = roleManager;
        _logger = logger;
    }

    public async Task SeedAsync(
        CancellationToken cancellationToken = default)
    {
        foreach (string roleName in ApplicationRoles.All)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (await _roleManager.RoleExistsAsync(roleName))
            {
                continue;
            }

            IdentityResult result = await _roleManager.CreateAsync(
                new IdentityRole<Guid>(roleName));

            if (result.Succeeded)
            {
                _logger.LogInformation(
                    "Rol de aplicación creado: {RoleName}",
                    roleName);

                continue;
            }

            // Protege contra dos instancias intentando crear el mismo rol.
            if (await _roleManager.RoleExistsAsync(roleName))
            {
                continue;
            }

            string errors = string.Join(
                "; ",
                result.Errors.Select(
                    error => $"{error.Code}: {error.Description}"));

            throw new InvalidOperationException(
                $"No fue posible crear el rol '{roleName}': {errors}");
        }
    }
}