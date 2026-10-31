using System.Text;
using CentroEducativo.Identity.Api.Application.Abstractions.Auditing;
using CentroEducativo.Identity.Api.Application.Abstractions.Files;
using CentroEducativo.Identity.Api.Application.Abstractions.Identity;
using CentroEducativo.Identity.Api.Application.Files;
using CentroEducativo.Identity.Api.Application.Users;
using CentroEducativo.Identity.Api.Domain.Constants;
using CentroEducativo.Identity.Api.Domain.Entities;
using CentroEducativo.Identity.Api.Infrastructure.Auditing;
using CentroEducativo.Identity.Api.Infrastructure.Identity;
using CentroEducativo.Identity.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace CentroEducativo.Identity.Api.Tests.Identity;

public sealed class UserRegistrationServiceTests
{
    [Fact]
    public async Task RegisterAsync_DatosValidos_DebeCrearTodoElConjunto()
    {
        var fileServices = new StubFileServices();

        await using var provider =
            CreateServiceProvider(fileServices);

        using var scope = provider.CreateScope();

        await SeedRoleAsync(
            scope.ServiceProvider,
            ApplicationRoles.Teacher);

        var service = scope.ServiceProvider
            .GetRequiredService<IUserRegistrationService>();

        var result = await service.RegisterAsync(
        CreateValidCommand() with
        {
            Email = "ana.lopez@example.test"
        });

        Assert.True(result.Succeeded);
        Assert.NotNull(result.UserId);
        Assert.Empty(result.Errors);

        var dbContext = scope.ServiceProvider
            .GetRequiredService<ApplicationDbContext>();

        var user = Assert.Single(
            await dbContext.Set<ApplicationUser>()
                .ToListAsync());

        Assert.Equal(result.UserId, user.Id);
        Assert.Equal(
            "ana.lopez@example.test",
            user.Email);

        Assert.Equal(
            "ANA.LOPEZ@EXAMPLE.TEST",
            user.NormalizedEmail);

        Assert.False(user.EmailConfirmed);
        Assert.NotNull(user.PasswordHash);
        Assert.NotEqual(
            "Prueba!Segura2026#",
            user.PasswordHash);

        var userManager = scope.ServiceProvider
            .GetRequiredService<UserManager<ApplicationUser>>();

        Assert.True(
            await userManager.IsInRoleAsync(
                user,
                ApplicationRoles.Teacher));

        var document = Assert.Single(
            await dbContext.Set<UserDocument>()
                .ToListAsync());

        Assert.Equal(user.Id, document.UserId);
        Assert.Equal(
            fileServices.StorageKey,
            document.StorageKey);
        Assert.Equal(
            fileServices.Sha256,
            document.Sha256);

        var outbox = Assert.Single(
            await dbContext.Set<AuditOutboxMessage>()
                .ToListAsync());

        Assert.Equal("UsuarioCreado", outbox.EventType);
        Assert.Equal(
            user.Id.ToString(),
            outbox.AggregateId);
        Assert.True(outbox.WasSuccessful);
        Assert.NotNull(outbox.AfterJson);

        Assert.False(
            outbox.AfterJson.Contains(
                "password",
                StringComparison.OrdinalIgnoreCase));

        Assert.Equal(1, fileServices.StoreCalls);
        Assert.Equal(0, fileServices.DeleteCalls);
    }

    [Fact]
    public async Task RegisterAsync_DatosInvalidos_NoDebeGuardarArchivo()
    {
        var fileServices = new StubFileServices();

        await using var provider =
            CreateServiceProvider(fileServices);

        using var scope = provider.CreateScope();

        var service = scope.ServiceProvider
            .GetRequiredService<IUserRegistrationService>();

        var command = new RegisterUserCommand(
            Nombres: string.Empty,
            Apellidos: string.Empty,
            UserName: string.Empty,
            PhoneNumber: string.Empty,
            Password: string.Empty,
            PasswordConfirmation: "diferente",
            Role: string.Empty,
            Document: null);

        var result = await service.RegisterAsync(command);

        Assert.False(result.Succeeded);
        Assert.Null(result.UserId);

        Assert.Contains(
            result.Errors,
            error => error.Code == "Nombres.Required");

        Assert.Contains(
            result.Errors,
            error => error.Code == "Document.Required");

        Assert.Equal(0, fileServices.ValidationCalls);
        Assert.Equal(0, fileServices.StoreCalls);
        Assert.Equal(0, fileServices.DeleteCalls);
    }

    [Fact]
    public async Task RegisterAsync_IdentityRechazaPassword_DebeEliminarArchivo()
    {
        var fileServices = new StubFileServices();

        await using var provider =
            CreateServiceProvider(fileServices);

        using var scope = provider.CreateScope();

        await SeedRoleAsync(
            scope.ServiceProvider,
            ApplicationRoles.Teacher);

        var service = scope.ServiceProvider
            .GetRequiredService<IUserRegistrationService>();

        var command = CreateValidCommand(
            password: "Ab1!");

        var result = await service.RegisterAsync(command);

        Assert.False(result.Succeeded);
        Assert.Null(result.UserId);

        Assert.Contains(
            result.Errors,
            error => error.Code.Contains(
                "Password",
                StringComparison.OrdinalIgnoreCase));

        Assert.Equal(1, fileServices.StoreCalls);
        Assert.Equal(1, fileServices.DeleteCalls);
        Assert.Equal(
            fileServices.StorageKey,
            fileServices.DeletedStorageKey);

        var dbContext = scope.ServiceProvider
            .GetRequiredService<ApplicationDbContext>();

        Assert.Empty(
            await dbContext.Set<ApplicationUser>()
                .ToListAsync());

        Assert.Empty(
            await dbContext.Set<UserDocument>()
                .ToListAsync());

        Assert.Empty(
            await dbContext.Set<AuditOutboxMessage>()
                .ToListAsync());
    }

    [Fact]
    public async Task RegisterAsync_CorreoSinExtension_DebeRechazarRegistro()
    {
        var fileServices = new StubFileServices();

        await using var provider =
            CreateServiceProvider(fileServices);

        using var scope = provider.CreateScope();

        var service = scope.ServiceProvider
            .GetRequiredService<IUserRegistrationService>();

        var command = CreateValidCommand() with
        {
            Email = "usuario@dominio"
        };

        var result = await service.RegisterAsync(command);

        Assert.False(result.Succeeded);

        Assert.Contains(
            result.Errors,
            error => error.Code == "Email.Invalid");

        // El archivo no debe almacenarse si falla la validación.
        Assert.Equal(0, fileServices.StoreCalls);
    }

    private static ServiceProvider CreateServiceProvider(
        StubFileServices fileServices)
    {
        var services = new ServiceCollection();

        services.AddLogging();
        services.AddHttpContextAccessor();

        services.AddSingleton<TimeProvider>(
            TimeProvider.System);

        services.AddDbContext<ApplicationDbContext>(
            options =>
            {
                options.UseInMemoryDatabase(
                    $"Registration-{Guid.NewGuid():N}");

                options.ConfigureWarnings(
                    warnings => warnings.Ignore(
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

                    options.User.AllowedUserNameCharacters =
                        "abcdefghijklmnopqrstuvwxyz"
                        + "ABCDEFGHIJKLMNOPQRSTUVWXYZ"
                        + "0123456789-._";
                })
            .AddRoles<IdentityRole<Guid>>()
            .AddEntityFrameworkStores<ApplicationDbContext>();

        services.AddSingleton<IFileValidationService>(
            fileServices);

        services.AddSingleton<IFileStorageService>(
            fileServices);

        services.AddScoped<
            IAuditOutboxService,
            AuditOutboxService>();

        services.AddScoped<
            IUserRegistrationService,
            UserRegistrationService>();

        return services.BuildServiceProvider(
            new ServiceProviderOptions
            {
                ValidateOnBuild = true,
                ValidateScopes = true
            });
    }

    private static async Task SeedRoleAsync(
        IServiceProvider serviceProvider,
        string roleName)
    {
        var roleManager = serviceProvider
            .GetRequiredService<
                RoleManager<IdentityRole<Guid>>>();

        var result = await roleManager.CreateAsync(
            new IdentityRole<Guid>
            {
                Id = Guid.NewGuid(),
                Name = roleName
            });

        Assert.True(
            result.Succeeded,
            string.Join(
                "; ",
                result.Errors.Select(
                    error => error.Description)));
    }

    private static RegisterUserCommand CreateValidCommand(
        string password = "Prueba!Segura2026#")
    {
        var bytes = Encoding.ASCII.GetBytes(
            "%PDF-1.7\nDocumento de prueba\n%%EOF");

        var stream = new MemoryStream(bytes);

        var document = new FormFile(
            stream,
            0,
            stream.Length,
            "Document",
            "identificacion.pdf")
        {
            Headers = new HeaderDictionary(),
            ContentType = "application/pdf"
        };

        return new RegisterUserCommand(
            Nombres: "Ana María",
            Apellidos: "López Pérez",
            UserName: "ana.lopez",
            PhoneNumber: "+502 5555-1234",
            Password: password,
            PasswordConfirmation: password,
            Role: ApplicationRoles.Teacher,
            Document: document,
            Email: "ana.lopez@example.test");
    }

    private sealed class StubFileServices
        : IFileValidationService,
          IFileStorageService
    {
        public string StorageKey { get; } =
            "2026/08/documento-seguro.pdf";

        public string Sha256 { get; } =
            new('a', 64);

        public int ValidationCalls { get; private set; }

        public int StoreCalls { get; private set; }

        public int DeleteCalls { get; private set; }

        public string? DeletedStorageKey { get; private set; }

        public Task<FileValidationResult> ValidateAsync(
            IFormFile? file,
            CancellationToken cancellationToken = default)
        {
            ValidationCalls++;

            return Task.FromResult(
                FileValidationResult.Success(
                    ".pdf",
                    "application/pdf"));
        }

        public Task<StoredFileResult> StoreAsync(
            IFormFile file,
            string normalizedExtension,
            CancellationToken cancellationToken = default)
        {
            StoreCalls++;

            return Task.FromResult(
                new StoredFileResult(
                    StorageKey,
                    "documento-seguro.pdf",
                    file.Length,
                    Sha256));
        }

        public Task DeleteIfExistsAsync(
            string storageKey,
            CancellationToken cancellationToken = default)
        {
            DeleteCalls++;
            DeletedStorageKey = storageKey;

            return Task.CompletedTask;
        }
    }
}