using System.Net;
using Microsoft.AspNetCore.HttpOverrides;
using CentroEducativo.Identity.Api.Domain.Entities;
using CentroEducativo.Identity.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.DataProtection;
using CentroEducativo.Identity.Api.Infrastructure.Security;
using Microsoft.Extensions.DependencyInjection.Extensions;
using CentroEducativo.Identity.Api.Application.Abstractions.Identity;
using CentroEducativo.Identity.Api.Infrastructure.Identity;
using CentroEducativo.Identity.Api.Middleware;
using CentroEducativo.Identity.Api.Application.Security;
using CentroEducativo.Identity.Api.Infrastructure.Security.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using CentroEducativo.Identity.Api.Application.Abstractions.Files;
using CentroEducativo.Identity.Api.Infrastructure.Files;
using CentroEducativo.Identity.Api.Application.Abstractions.Auditing;
using CentroEducativo.Identity.Api.Infrastructure.Auditing;
using CentroEducativo.Identity.Api.Infrastructure.Security.Jwt;
using CentroEducativo.Identity.Api.Application.Abstractions.Authentication;
using CentroEducativo.Identity.Api.Infrastructure.Security.Mfa;
using CentroEducativo.Identity.Api.Domain.Constants;
using CentroEducativo.Identity.Api.Application.StressTesting;
using CentroEducativo.Identity.Api.Infrastructure.StressTesting;
using CentroEducativo.Identity.Api.Application.Abstractions.Academic;
using CentroEducativo.Identity.Api.Infrastructure.Academic;
using CentroEducativo.Identity.Api.Application.Abstractions.Reports;
using CentroEducativo.Identity.Api.Infrastructure.Reports;

var builder = WebApplication.CreateBuilder(args);

// Configuración opcional del proxy inverso.
// En Production, el valor se proporcionará
// mediante ReverseProxy__KnownProxyIp.
var trustedProxyIpText =
    builder.Configuration["ReverseProxy:KnownProxyIp"];

if (!string.IsNullOrWhiteSpace(trustedProxyIpText))
{
    if (!IPAddress.TryParse(
        trustedProxyIpText,
        out var trustedProxyIp))
    {
        throw new InvalidOperationException(
            "ReverseProxy:KnownProxyIp no contiene una IP válida.");
    }

    builder.Services.Configure<ForwardedHeadersOptions>(
        options =>
        {
            options.ForwardedHeaders =
                ForwardedHeaders.XForwardedFor |
                ForwardedHeaders.XForwardedProto;

            options.ForwardLimit = 1;

            // Aceptar encabezados solamente
            // del proxy configurado.
            options.KnownNetworks.Clear();
            options.KnownProxies.Clear();
            options.KnownProxies.Add(trustedProxyIp);
        });
}

builder.WebHost.ConfigureKestrel(options =>
{
    options.AddServerHeader = false;
});

var sqlConnectionString =
    builder.Configuration.GetConnectionString("SqlServer")
    ?? throw new InvalidOperationException(
        "No se encontró la conexión SQL Server en User Secrets.");

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

builder.Services.AddSingleton<TimeProvider>(TimeProvider.System);

builder.Services
    .AddDataProtection()
    .SetApplicationName("CentroEducativo.Identity.Api");

builder.Services.AddDbContext<ApplicationDbContext>(options =>
{
    options.UseSqlServer(
        sqlConnectionString,
        sqlOptions =>
        {
            sqlOptions.EnableRetryOnFailure(
                maxRetryCount: 3,
                maxRetryDelay: TimeSpan.FromSeconds(5),
                errorNumbersToAdd: null);
        });
});

builder.Services
    .AddIdentityCore<ApplicationUser>(options =>
    {
        options.Password.RequiredLength = 12;
        options.Password.RequiredUniqueChars = 4;
        options.Password.RequireDigit = true;
        options.Password.RequireLowercase = true;
        options.Password.RequireUppercase = true;
        options.Password.RequireNonAlphanumeric = true;

        options.Lockout.AllowedForNewUsers = true;
        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.DefaultLockoutTimeSpan =
            TimeSpan.FromMinutes(15);

        options.User.RequireUniqueEmail = false;
        options.User.AllowedUserNameCharacters =
            "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789-._";
    })
    .AddRoles<IdentityRole<Guid>>()
    .AddEntityFrameworkStores<ApplicationDbContext>()
    .AddSignInManager()
    .AddDefaultTokenProviders();

builder.Services
    .AddOptions<Argon2PasswordHasherOptions>()
    .Validate(
        options =>
            options.MemorySizeKiB >= 19 * 1024 &&
            options.MemorySizeKiB <= 256 * 1024,
        "La memoria configurada para Argon2id no es válida.")
    .Validate(
        options =>
            options.Iterations is >= 2 and <= 10,
        "Las iteraciones configuradas para Argon2id no son válidas.")
    .Validate(
        options =>
            options.DegreeOfParallelism is >= 1 and <= 16,
        "El paralelismo configurado para Argon2id no es válido.")
    .Validate(
        options =>
            options.SaltSize is >= 16 and <= 64,
        "El tamaño del salt no es válido.")
    .Validate(
        options =>
            options.HashSize is >= 32 and <= 64,
        "El tamaño del hash no es válido.")
    .ValidateOnStart();

builder.Services.Replace(
    ServiceDescriptor.Scoped<
        IPasswordHasher<ApplicationUser>,
        Argon2PasswordHasher>());

builder.Services
    .AddOptions<BootstrapAdministratorOptions>()
    .Bind(
        builder.Configuration.GetSection(
            BootstrapAdministratorOptions.SectionName))
    .Validate(
        options =>
            !options.Enabled
            || (
                (options.UserName?
                    .Trim()
                    .Length ?? 0)
                    is > 0 and <= 256

                && (options.Nombres?
                    .Trim()
                    .Length ?? 0)
                    is > 0 and <= 100

                && (options.Apellidos?
                    .Trim()
                    .Length ?? 0)
                    is > 0 and <= 100

                && (options.PhoneNumber?
                    .Trim()
                    .Length ?? 0)
                    is > 0 and <= 30
            ),
        "Los datos del administrador inicial "
        + "no están completos o exceden "
        + "la longitud permitida.")
    .Validate(
        options =>
            !options.Enabled
            || (options.Password?.Length ?? 0)
                is >= 12 and <= 128,
        "La contraseña del administrador inicial "
        + "debe tener entre 12 y 128 caracteres.")
    .ValidateOnStart();

builder.Services.AddScoped<IIdentitySeeder, IdentitySeeder>();

builder.Services.AddJwtAuthentication(
    builder.Configuration);

builder.Services.AddAuthorization(options =>
{
    options.AddPolicy(
        "StressTestAdministrator",
        policy =>
        {
            policy.RequireAuthenticatedUser();
            policy.RequireRole(
                ApplicationRoles.Administrator);
            policy.RequireClaim("amr", "mfa");
        });

    options.AddPolicy(
        "AttendanceReportReaders",
        policy =>
        {
            policy.RequireAuthenticatedUser();

            policy.RequireRole(
                ApplicationRoles.Administrator,
                ApplicationRoles.Director,
                ApplicationRoles.Secretary
            );

            policy.RequireClaim("amr", "mfa");
        });
});

builder.Services.AddHttpContextAccessor();

builder.Services.AddScoped<
    ISeedDataService,
    SqlServerSeedDataService>();

builder.Services.AddScoped<
    IAcademicReadService>(
        _ =>
            new SqlServerAcademicReadService(
                sqlConnectionString));

builder.Services.AddScoped<
    IAcademicWriteService,
    SqlServerAcademicWriteService>();
builder.Services.AddScoped<
    IAcademicCycleManagementService,
    SqlServerAcademicCycleManagementService>();
builder.Services.AddScoped<
    IAcademicGroupManagementService,
    SqlServerAcademicGroupManagementService>();
builder.Services.AddScoped<
    IAcademicCourseManagementService,
    SqlServerAcademicCourseManagementService>();
builder.Services.AddScoped<
    IAcademicScheduleDraftManagementService,
    SqlServerAcademicScheduleDraftManagementService>();
builder.Services.AddScoped<
    IAcademicScheduleSlotService,
    SqlServerAcademicScheduleSlotService>();
builder.Services.AddScoped<
    IAcademicDemoCycleSwitchService,
    SqlServerAcademicDemoCycleSwitchService>();

builder.Services.AddScoped<
    IAcademicScheduleReadService>(
    _ =>
        new SqlServerAcademicScheduleReadService(
            sqlConnectionString));

builder.Services.AddScoped<
    IAttendanceReportReadService>(
    _ =>
        new SqlServerAttendanceReportReadService(
            sqlConnectionString));

builder.Services.AddApplicationRateLimiting();

builder.Services.AddSingleton<
    IFileValidationService,
    MagicNumberFileValidationService>();

builder.Services
    .AddOptions<FileStorageOptions>()
    .Bind(
        builder.Configuration.GetSection(
            FileStorageOptions.SectionName))
    .Validate(
        options =>
            !string.IsNullOrWhiteSpace(options.RootPath),
        "La ruta de almacenamiento es obligatoria.")
    .Validate(
        options =>
            options.BufferSize is >= 4096 and <= 1048576,
        "El tamaño del búfer no es válido.")
    .ValidateOnStart();

builder.Services.AddSingleton<
    IFileStorageService,
    LocalFileStorageService>();

builder.Services.AddScoped<
    IAuditOutboxService,
    AuditOutboxService>();

builder.Services.AddScoped<
    IUserRegistrationService,
    UserRegistrationService>();

builder.Services.AddScoped<
    IAuthenticationTokenService,
    JwtAuthenticationTokenService>();

builder.Services
    .AddOptions<MfaChallengeOptions>()
    .Bind(
        builder.Configuration.GetSection(
            MfaChallengeOptions.SectionName))
    .Validate(
        options =>
            options.LifetimeMinutes is >= 2 and <= 10,
        "La duración del desafío MFA debe estar "
        + "entre 2 y 10 minutos.")
    .ValidateOnStart();

builder.Services.AddScoped<
    IMfaChallengeService,
    MfaChallengeService>();

builder.Services.AddScoped<
    IPasswordLoginService,
    PasswordLoginService>();

builder.Services
    .AddOptions<MfaAuthenticatorOptions>()
    .Bind(
        builder.Configuration.GetSection(
            MfaAuthenticatorOptions.SectionName))
    .Validate(
        options =>
            !string.IsNullOrWhiteSpace(
                options.Issuer)
            && options.Issuer.Trim().Length <= 64
            && !options.Issuer.Contains(':'),
        "El emisor de Authenticator no es válido.")
    .ValidateOnStart();

builder.Services.AddScoped<
    IRefreshSessionService,
    RefreshSessionService>();

builder.Services.AddScoped<
    IAuthenticatorSetupService,
    AuthenticatorSetupService>();

builder.Services.AddScoped<
    IMfaVerificationService,
    MfaVerificationService>();

// Servicio de escritura de asistencia académica.
builder.Services.AddScoped<
    CentroEducativo.Identity.Api.Application.Abstractions.Attendance.IAttendanceWriteService,
    CentroEducativo.Identity.Api.Infrastructure.Attendance.SqlServerAttendanceWriteService>();

// Servicio de administración y desactivación de usuarios.
builder.Services.AddScoped<
    CentroEducativo.Identity.Api.Application.Abstractions.Identity.IUserAdministrationService,
    CentroEducativo.Identity.Api.Infrastructure.Identity.SqlServerUserAdministrationService>();

var app = builder.Build();

await using (var scope = app.Services.CreateAsyncScope())
{
    var identitySeeder =
        scope.ServiceProvider.GetRequiredService<IIdentitySeeder>();

    await identitySeeder.SeedAsync();
}

app.UseForwardedHeaders();

app.UseMiddleware<CorrelationIdMiddleware>();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();
app.UseRouting();
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();
app.MapControllers();
app.Run();
