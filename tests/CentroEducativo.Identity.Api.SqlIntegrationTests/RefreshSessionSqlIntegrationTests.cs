
using CentroEducativo.Identity.Api.Application.Abstractions.Authentication;
using CentroEducativo.Identity.Api.Domain.Constants;
using CentroEducativo.Identity.Api.Domain.Entities;
using CentroEducativo.Identity.Api.Infrastructure.Persistence;
using CentroEducativo.Identity.Api.Infrastructure.Security.Jwt;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Data.SqlClient;

namespace CentroEducativo.Identity.Api.SqlIntegrationTests;

public sealed class RefreshSessionSqlIntegrationTests
{
    [Fact]
    public async Task Renovacion_DebeRotarRevocarYRechazarReutilizacion()
    {
        // No se permite escribir antes de validar la
        // conexión, el usuario y la base de pruebas.
        await using var sql =
            await SqlTestDatabaseGuard.OpenValidatedAsync();

        var userId = Guid.NewGuid();
        var roleId = Guid.NewGuid();

        try
        {
            var services = new ServiceCollection();

            services.AddLogging();

            services.AddDbContext<ApplicationDbContext>(
                options => options.UseSqlServer(sql));

            services.AddIdentityCore<ApplicationUser>()
                .AddRoles<IdentityRole<Guid>>()
                .AddEntityFrameworkStores<ApplicationDbContext>();

            services.AddSingleton<TimeProvider>(
                TimeProvider.System);

            services.Configure<JwtOptions>(options =>
            {
                options.Issuer = "CentroEducativo.Identity.Api";
                options.Audience = "CentroEducativo.Angular";
                options.SigningKey = Convert.ToBase64String(
                    Enumerable.Repeat((byte)0x5A, 64).ToArray());
                options.AccessTokenMinutes = 10;
                options.RefreshTokenDays = 7;
            });

            services.AddScoped<
                IAuthenticationTokenService,
                JwtAuthenticationTokenService>();

            services.AddScoped<
                IRefreshSessionService,
                RefreshSessionService>();

            using var provider = services.BuildServiceProvider();
            using var scope = provider.CreateScope();

            var db = scope.ServiceProvider
                .GetRequiredService<ApplicationDbContext>();

            var tokenService = scope.ServiceProvider
                .GetRequiredService<IAuthenticationTokenService>();

            var sessionService = scope.ServiceProvider
                .GetRequiredService<IRefreshSessionService>();

            var userName = $"refresh.it.{userId:N}";

            var user = new ApplicationUser
            {
                Id = userId,
                UserName = userName,
                NormalizedUserName = userName.ToUpperInvariant(),
                Nombres = "Usuario",
                Apellidos = "Integracion",
                Activo = true,
                TwoFactorEnabled = true
            };

            var role = new IdentityRole<Guid>
            {
                Id = roleId,
                Name = ApplicationRoles.Teacher,
                NormalizedName =
                    ApplicationRoles.Teacher.ToUpperInvariant()
            };

            db.Users.Add(user);
            db.Roles.Add(role);

            db.UserRoles.Add(new IdentityUserRole<Guid>
            {
                UserId = userId,
                RoleId = roleId
            });

            await db.SaveChangesAsync();

            // Simula credenciales emitidas después de MFA.
            var original = tokenService.Issue(
                user,
                new[] { ApplicationRoles.Teacher },
                mfaVerified: true);

            await db.SaveChangesAsync();

            // Primera renovación.
            var renewed = await sessionService.RenewAsync(
                original.RefreshToken,
                CancellationToken.None);

            Assert.NotNull(renewed);

            Assert.NotEqual(
                original.RefreshToken,
                renewed.RefreshToken);

            Assert.NotEqual(
                original.AccessToken,
                renewed.AccessToken);

            // El token anterior ya no debe funcionar.
            var reused = await sessionService.RenewAsync(
                original.RefreshToken,
                CancellationToken.None);

            Assert.Null(reused);

            // Verificación con un DbContext independiente.
            var options = new DbContextOptionsBuilder<
                ApplicationDbContext>()
                .UseSqlServer(sql)
                .Options;

            await using (var verificationDb =
                new ApplicationDbContext(options))
            {
                var previous = await verificationDb.RefreshTokens
                    .AsNoTracking()
                    .SingleAsync(
                        x => x.Id == original.RefreshTokenId);

                Assert.NotNull(previous.RevokedAtUtc);

                Assert.Equal(
                    renewed.RefreshTokenId,
                    previous.ReplacedByTokenId);
            }
            
            
            // Validar que un usuario desactivado
            // no pueda renovar su sesión.
            var tokensAntes =
                await db.RefreshTokens.CountAsync(
                    x => x.UserId == userId);

            user.Activo = false;
            await db.SaveChangesAsync();

            var renovacionBloqueada =
                await sessionService.RenewAsync(
                    renewed.RefreshToken,
                    CancellationToken.None);

            Assert.Null(renovacionBloqueada);

            // No debe haberse generado otro token.
            var tokensDespues =
                await db.RefreshTokens.CountAsync(
                    x => x.UserId == userId);

            Assert.Equal(tokensAntes, tokensDespues);

            // Restaurar el usuario temporal para
            // continuar con la prueba de logout.
            user.Activo = true;
            await db.SaveChangesAsync();

            // Cierre de sesión: revocar token renovado.
            await sessionService.RevokeAsync(
                renewed.RefreshToken,
                CancellationToken.None);

            var afterLogout = await sessionService.RenewAsync(
                renewed.RefreshToken,
                CancellationToken.None);

            Assert.Null(afterLogout);
            
            // PRUEBA: Un Refresh Token vencido
            // no debe permitir renovar la sesión.

            var expiredToken = tokenService.Issue(
                user,
                new[] { ApplicationRoles.Teacher },
                mfaVerified: true);

            await db.SaveChangesAsync();

            var now = DateTimeOffset.UtcNow;

            // Simular un token que fue emitido
            // hace dos días y venció ayer.
            var updated = await db.RefreshTokens
                .Where(x =>
                    x.Id == expiredToken.RefreshTokenId)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(
                        x => x.CreatedAtUtc,
                        now.AddDays(-2))
                    .SetProperty(
                        x => x.ExpiresAtUtc,
                        now.AddDays(-1)));

            Assert.Equal(1, updated);

            var tokensBefore =
                await db.RefreshTokens
                    .AsNoTracking()
                    .CountAsync(x => x.UserId == userId);

            var rejectedExpired =
                await sessionService.RenewAsync(
                    expiredToken.RefreshToken,
                    CancellationToken.None);

            Assert.Null(rejectedExpired);

            var tokensAfter =
                await db.RefreshTokens
                    .AsNoTracking()
                    .CountAsync(x => x.UserId == userId);

            // No deben emitirse tokens adicionales.
            Assert.Equal(tokensBefore, tokensAfter);

            
            // PRUEBA: Dos solicitudes simultaneas
            // no deben renovar dos veces el mismo token.

            var concurrentToken = tokenService.Issue(
                user,
                new[] { ApplicationRoles.Teacher },
                mfaVerified: true);

            await db.SaveChangesAsync();

            var tokensAntesConcurrencia =
                await db.RefreshTokens
                    .AsNoTracking()
                    .CountAsync(x => x.UserId == userId);

            // Dos conexiones independientes, ambas
            // validadas contra la base de pruebas.
            await using var sqlA =
                await SqlTestDatabaseGuard.OpenValidatedAsync();

            await using var sqlB =
                await SqlTestDatabaseGuard.OpenValidatedAsync();

            using var providerA =
                CreateConcurrentProvider(sqlA);

            using var providerB =
                CreateConcurrentProvider(sqlB);

            using var scopeA = providerA.CreateScope();
            using var scopeB = providerB.CreateScope();

            var serviceA = scopeA.ServiceProvider
                .GetRequiredService<IRefreshSessionService>();

            var serviceB = scopeB.ServiceProvider
                .GetRequiredService<IRefreshSessionService>();

            var resultados = await Task.WhenAll(
                serviceA.RenewAsync(
                    concurrentToken.RefreshToken,
                    CancellationToken.None),
                serviceB.RenewAsync(
                    concurrentToken.RefreshToken,
                    CancellationToken.None));

            // Solo una renovacion puede ser exitosa.
            Assert.Single(
                resultados.Where(x => x is not null));

            var tokensDespuesConcurrencia =
                await db.RefreshTokens
                    .AsNoTracking()
                    .CountAsync(x => x.UserId == userId);

            Assert.Equal(
                tokensAntesConcurrencia + 1,
                tokensDespuesConcurrencia);

            var originalConcurrente =
                await db.RefreshTokens
                    .AsNoTracking()
                    .SingleAsync(
                        x => x.Id == concurrentToken.RefreshTokenId);

            Assert.NotNull(originalConcurrente.RevokedAtUtc);
            Assert.NotNull(originalConcurrente.ReplacedByTokenId);


        }
      

        finally
        {
            // Solo se eliminan registros identificados
            // por los GUID exclusivos de esta prueba.
            await using var cleanup = sql.CreateCommand();

            cleanup.CommandText = """
                DELETE FROM dbo.TokensRenovacion
                WHERE UserId = @UserId;

                DELETE FROM dbo.UsuarioRoles
                WHERE UserId = @UserId;

                DELETE FROM dbo.Usuarios
                WHERE Id = @UserId;

                DELETE FROM dbo.Roles
                WHERE Id = @RoleId;
                """;

            cleanup.Parameters.AddWithValue("@UserId", userId);
            cleanup.Parameters.AddWithValue("@RoleId", roleId);

            await cleanup.ExecuteNonQueryAsync();
        }
    }

    
    private static ServiceProvider CreateConcurrentProvider(
        SqlConnection connection)
    {
        var services = new ServiceCollection();

        services.AddLogging();

        services.AddDbContext<ApplicationDbContext>(
            options => options.UseSqlServer(connection));

        services.AddIdentityCore<ApplicationUser>()
            .AddRoles<IdentityRole<Guid>>()
            .AddEntityFrameworkStores<ApplicationDbContext>();

        services.AddSingleton<TimeProvider>(
            TimeProvider.System);

        services.Configure<JwtOptions>(options =>
        {
            options.Issuer = "CentroEducativo.Identity.Api";
            options.Audience = "CentroEducativo.Angular";

            // Clave exclusiva de pruebas.
            options.SigningKey = Convert.ToBase64String(
                Enumerable.Repeat((byte)0x5A, 64).ToArray());

            options.AccessTokenMinutes = 10;
            options.RefreshTokenDays = 7;
        });

        services.AddScoped<
            IAuthenticationTokenService,
            JwtAuthenticationTokenService>();

        services.AddScoped<
            IRefreshSessionService,
            RefreshSessionService>();

        return services.BuildServiceProvider();
    }

}
