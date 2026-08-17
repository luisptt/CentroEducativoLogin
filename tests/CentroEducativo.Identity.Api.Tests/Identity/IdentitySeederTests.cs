using CentroEducativo.Identity.Api.Application.Abstractions.Auditing;
using CentroEducativo.Identity.Api.Application.Abstractions.Identity;
using CentroEducativo.Identity.Api.Domain.Constants;
using CentroEducativo.Identity.Api.Domain.Entities;
using CentroEducativo.Identity.Api.Infrastructure.Auditing;
using CentroEducativo.Identity.Api.Infrastructure.Identity;
using CentroEducativo.Identity.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace CentroEducativo.Identity.Api.Tests.Identity;

public sealed class IdentitySeederTests
{
    private const string AdministratorUserName =
        "administrador.inicial";

    private const string AdministratorPassword =
        "Admin-Prueba_2026!";

    private static readonly DateTimeOffset TestTime =
        new(
            2026,
            8,
            16,
            12,
            0,
            0,
            TimeSpan.Zero);

    [Fact]
    public async Task SeedAsync_Habilitado_DebeCrearRolesAdministradorYAuditoria()
    {
        await using var provider =
            CreateServiceProvider(
                administratorEnabled: true);

        await using var scope =
            provider.CreateAsyncScope();

        var seeder =
            scope.ServiceProvider
                .GetRequiredService<IIdentitySeeder>();

        await seeder.SeedAsync();

        var dbContext =
            scope.ServiceProvider
                .GetRequiredService<ApplicationDbContext>();

        var roles =
            await dbContext
                .Set<IdentityRole<Guid>>()
                .ToListAsync();

        Assert.Equal(
            ApplicationRoles.All.Count,
            roles.Count);

        foreach (var roleName in ApplicationRoles.All)
        {
            Assert.Contains(
                roles,
                role =>
                    string.Equals(
                        role.Name,
                        roleName,
                        StringComparison.Ordinal));
        }

        var userManager =
            scope.ServiceProvider
                .GetRequiredService<
                    UserManager<ApplicationUser>>();

        var administrator =
            await userManager.FindByNameAsync(
                AdministratorUserName);

        Assert.NotNull(administrator);

        Assert.Equal(
            "Administrador",
            administrator.Nombres);

        Assert.Equal(
            "Inicial",
            administrator.Apellidos);

        Assert.Equal(
            "+502 5555-0000",
            administrator.PhoneNumber);

        Assert.True(administrator.Activo);
        Assert.True(administrator.LockoutEnabled);
        Assert.False(administrator.TwoFactorEnabled);

        Assert.Equal(
            TestTime,
            administrator.CreadoEnUtc);

        Assert.NotNull(
            administrator.PasswordHash);

        Assert.NotEqual(
            AdministratorPassword,
            administrator.PasswordHash);

        Assert.True(
            await userManager.CheckPasswordAsync(
                administrator,
                AdministratorPassword));

        Assert.True(
            await userManager.IsInRoleAsync(
                administrator,
                ApplicationRoles.Administrator));

        var outboxMessage =
            Assert.Single(
                await dbContext
                    .Set<AuditOutboxMessage>()
                    .ToListAsync());

        Assert.Equal(
            "AdministradorInicialCreado",
            outboxMessage.EventType);

        Assert.Equal(
            "Usuario",
            outboxMessage.AggregateType);

        Assert.Equal(
            administrator.Id.ToString(),
            outboxMessage.AggregateId);

        Assert.True(
            outboxMessage.WasSuccessful);

        Assert.NotNull(
            outboxMessage.AfterJson);

        Assert.DoesNotContain(
            AdministratorPassword,
            outboxMessage.AfterJson);

        Assert.False(
            outboxMessage.AfterJson.Contains(
                "password",
                StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task SeedAsync_DosVeces_NoDebeDuplicarAdministradorNiAuditoria()
    {
        await using var provider =
            CreateServiceProvider(
                administratorEnabled: true);

        await using var scope =
            provider.CreateAsyncScope();

        var seeder =
            scope.ServiceProvider
                .GetRequiredService<IIdentitySeeder>();

        await seeder.SeedAsync();
        await seeder.SeedAsync();

        var dbContext =
            scope.ServiceProvider
                .GetRequiredService<ApplicationDbContext>();

        Assert.Single(
            await dbContext
                .Set<ApplicationUser>()
                .ToListAsync());

        Assert.Single(
            await dbContext
                .Set<IdentityUserRole<Guid>>()
                .ToListAsync());

        Assert.Single(
            await dbContext
                .Set<AuditOutboxMessage>()
                .ToListAsync());

        var roles =
            await dbContext
                .Set<IdentityRole<Guid>>()
                .ToListAsync();

        Assert.Equal(
            ApplicationRoles.All.Count,
            roles.Count);
    }

    [Fact]
    public async Task SeedAsync_Deshabilitado_DebeCrearSoloRoles()
    {
        await using var provider =
            CreateServiceProvider(
                administratorEnabled: false);

        await using var scope =
            provider.CreateAsyncScope();

        var seeder =
            scope.ServiceProvider
                .GetRequiredService<IIdentitySeeder>();

        await seeder.SeedAsync();

        var dbContext =
            scope.ServiceProvider
                .GetRequiredService<ApplicationDbContext>();

        var roles =
            await dbContext
                .Set<IdentityRole<Guid>>()
                .ToListAsync();

        Assert.Equal(
            ApplicationRoles.All.Count,
            roles.Count);

        Assert.Empty(
            await dbContext
                .Set<ApplicationUser>()
                .ToListAsync());

        Assert.Empty(
            await dbContext
                .Set<IdentityUserRole<Guid>>()
                .ToListAsync());

        Assert.Empty(
            await dbContext
                .Set<AuditOutboxMessage>()
                .ToListAsync());
    }

    [Fact]
    public async Task SeedAsync_UsuarioExistenteSinRol_DebeFallarSinEscalarPrivilegios()
    {
        await using var provider =
            CreateServiceProvider(
                administratorEnabled: true);

        await using var scope =
            provider.CreateAsyncScope();

        var userManager =
            scope.ServiceProvider
                .GetRequiredService<
                    UserManager<ApplicationUser>>();

        var existingUser =
            new ApplicationUser
            {
                Id = Guid.NewGuid(),
                UserName =
                    AdministratorUserName,
                Nombres =
                    "Usuario",
                Apellidos =
                    "Existente",
                PhoneNumber =
                    "+502 5555-1111",
                Activo = true,
                LockoutEnabled = true,
                CreadoEnUtc =
                    TestTime.AddDays(-1)
            };

        var createResult =
            await userManager.CreateAsync(
                existingUser,
                "Usuario-Existente_2026!");

        Assert.True(
            createResult.Succeeded,
            string.Join(
                " | ",
                createResult.Errors.Select(
                    error =>
                        error.Description)));

        var seeder =
            scope.ServiceProvider
                .GetRequiredService<IIdentitySeeder>();

        await Assert.ThrowsAsync<
            InvalidOperationException>(
                () => seeder.SeedAsync());

        var storedUser =
            await userManager.FindByNameAsync(
                AdministratorUserName);

        Assert.NotNull(storedUser);

        Assert.False(
            await userManager.IsInRoleAsync(
                storedUser,
                ApplicationRoles.Administrator));

        var dbContext =
            scope.ServiceProvider
                .GetRequiredService<ApplicationDbContext>();

        Assert.Single(
            await dbContext
                .Set<ApplicationUser>()
                .ToListAsync());

        Assert.Empty(
            await dbContext
                .Set<IdentityUserRole<Guid>>()
                .ToListAsync());

        Assert.Empty(
            await dbContext
                .Set<AuditOutboxMessage>()
                .ToListAsync());
    }

    private static ServiceProvider
        CreateServiceProvider(
            bool administratorEnabled)
    {
        var services =
            new ServiceCollection();

        services.AddLogging();
        services.AddHttpContextAccessor();

        services.AddSingleton<TimeProvider>(
            new FixedTimeProvider(TestTime));

        services.AddDbContext<ApplicationDbContext>(
            options =>
            {
                options
                    .UseInMemoryDatabase(
                        $"IdentitySeeder-"
                        + $"{Guid.NewGuid():N}")
                    .ConfigureWarnings(
                        warnings =>
                            warnings.Ignore(
                                InMemoryEventId
                                    .TransactionIgnoredWarning));
            });

        services
            .AddIdentityCore<ApplicationUser>(
                options =>
                {
                    options.Password.RequiredLength = 12;
                    options.Password.RequiredUniqueChars = 4;
                    options.Password.RequireDigit = true;
                    options.Password.RequireLowercase = true;
                    options.Password.RequireUppercase = true;
                    options.Password
                        .RequireNonAlphanumeric = true;

                    options.Lockout.AllowedForNewUsers = true;
                    options.Lockout
                        .MaxFailedAccessAttempts = 5;

                    options.User
                        .AllowedUserNameCharacters =
                            "abcdefghijklmnopqrstuvwxyz"
                            + "ABCDEFGHIJKLMNOPQRSTUVWXYZ"
                            + "0123456789-._";
                })
            .AddRoles<IdentityRole<Guid>>()
            .AddEntityFrameworkStores<
                ApplicationDbContext>();

        services.Configure<
            BootstrapAdministratorOptions>(
                options =>
                {
                    options.Enabled =
                        administratorEnabled;

                    options.UserName =
                        AdministratorUserName;

                    options.Password =
                        AdministratorPassword;

                    options.Nombres =
                        "Administrador";

                    options.Apellidos =
                        "Inicial";

                    options.PhoneNumber =
                        "+502 5555-0000";
                });

        services.AddScoped<
            IAuditOutboxService,
            AuditOutboxService>();

        services.AddScoped<
            IIdentitySeeder,
            IdentitySeeder>();

        return services.BuildServiceProvider(
            new ServiceProviderOptions
            {
                ValidateOnBuild = true,
                ValidateScopes = true
            });
    }

    private sealed class FixedTimeProvider
        : TimeProvider
    {
        private readonly DateTimeOffset _utcNow;

        public FixedTimeProvider(
            DateTimeOffset utcNow)
        {
            _utcNow = utcNow;
        }

        public override DateTimeOffset GetUtcNow()
        {
            return _utcNow;
        }
    }
}