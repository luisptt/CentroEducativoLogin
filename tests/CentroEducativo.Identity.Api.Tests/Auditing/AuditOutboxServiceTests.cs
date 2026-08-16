using System.Net;
using System.Security.Claims;
using System.Text.Json;
using CentroEducativo.Identity.Api.Application.Auditing;
using CentroEducativo.Identity.Api.Domain.Entities;
using CentroEducativo.Identity.Api.Infrastructure.Auditing;
using CentroEducativo.Identity.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace CentroEducativo.Identity.Api.Tests.Auditing;

public sealed class AuditOutboxServiceTests
{
    [Fact]
    public void Enqueue_DebeAgregarMensajeYCapturarContextoHttp()
    {
        using var dbContext = CreateDbContext();

        var actorId = Guid.NewGuid();

        var httpContext = new DefaultHttpContext
        {
            TraceIdentifier = "audit-prueba-001",
            User = new ClaimsPrincipal(
                new ClaimsIdentity(
                    new[]
                    {
                        new Claim(
                            ClaimTypes.NameIdentifier,
                            actorId.ToString()),
                        new Claim(
                            ClaimTypes.Name,
                            "admin.prueba"),
                        new Claim(
                            ClaimTypes.Role,
                            "Administrador")
                    },
                    authenticationType: "Prueba"))
        };

        httpContext.Connection.RemoteIpAddress =
            IPAddress.Parse("127.0.0.1");

        httpContext.Request.Headers.UserAgent =
            "CentroEducativo-Pruebas/1.0";

        var httpContextAccessor = new HttpContextAccessor
        {
            HttpContext = httpContext
        };

        var service = new AuditOutboxService(
            dbContext,
            httpContextAccessor,
            TimeProvider.System);

        service.Enqueue(
            new AuditEvent(
                EventType: "UsuarioCreado",
                AggregateType: "Usuario",
                AggregateId: actorId.ToString(),
                WasSuccessful: true,
                Before: null,
                After: new
                {
                    nombres = "Ana",
                    activo = true
                }));

        var entry = Assert.Single(
            dbContext.ChangeTracker
                .Entries<AuditOutboxMessage>());

        Assert.Equal(EntityState.Added, entry.State);

        var message = entry.Entity;

        Assert.Equal("UsuarioCreado", message.EventType);
        Assert.Equal("Usuario", message.AggregateType);
        Assert.Equal(actorId.ToString(), message.AggregateId);
        Assert.True(message.WasSuccessful);

        Assert.Equal(actorId, message.ActorUserId);
        Assert.Equal("admin.prueba", message.ActorUserName);
        Assert.Equal("Administrador", message.ActorRole);

        Assert.Equal("127.0.0.1", message.IpAddress);
        Assert.Equal(
            "CentroEducativo-Pruebas/1.0",
            message.UserAgent);
        Assert.Equal(
            "audit-prueba-001",
            message.CorrelationId);

        Assert.NotNull(message.AfterJson);

        using var afterDocument =
            JsonDocument.Parse(message.AfterJson);

        Assert.Equal(
            "Ana",
            afterDocument.RootElement
                .GetProperty("nombres")
                .GetString());

        Assert.True(
            afterDocument.RootElement
                .GetProperty("activo")
                .GetBoolean());
    }

    [Fact]
    public void Enqueue_DebeRechazarCamposSensibles()
    {
        using var dbContext = CreateDbContext();

        var service = new AuditOutboxService(
            dbContext,
            new HttpContextAccessor(),
            TimeProvider.System);

        Assert.Throws<InvalidOperationException>(
            () => service.Enqueue(
                new AuditEvent(
                    EventType: "UsuarioActualizado",
                    AggregateType: "Usuario",
                    AggregateId: Guid.NewGuid().ToString(),
                    WasSuccessful: true,
                    After: new
                    {
                        nombre = "Ana",
                        password = "NoDebeRegistrarse"
                    })));

        Assert.Empty(
            dbContext.ChangeTracker
                .Entries<AuditOutboxMessage>());
    }

    [Fact]
    public void Enqueue_SinContextoHttp_DebeGenerarCorrelationIdSeguro()
    {
        using var dbContext = CreateDbContext();

        var service = new AuditOutboxService(
            dbContext,
            new HttpContextAccessor(),
            TimeProvider.System);

        service.Enqueue(
            new AuditEvent(
                EventType: "OperacionInterna",
                AggregateType: "Sistema",
                AggregateId: null,
                WasSuccessful: true,
                After: new
                {
                    resultado = "Correcto"
                }));

        var message = Assert.Single(
            dbContext.ChangeTracker
                .Entries<AuditOutboxMessage>())
            .Entity;

        Assert.Null(message.ActorUserId);
        Assert.Null(message.ActorUserName);
        Assert.Null(message.ActorRole);
        Assert.Null(message.IpAddress);

        Assert.Matches(
            "^[0-9a-f]{32}$",
            message.CorrelationId);
    }

    private static ApplicationDbContext CreateDbContext()
    {
        var options =
            new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseInMemoryDatabase(
                    $"AuditOutbox-{Guid.NewGuid():N}")
                .Options;

        return new ApplicationDbContext(options);
    }
}