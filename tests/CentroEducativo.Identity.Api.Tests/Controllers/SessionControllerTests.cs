using System.Reflection;
using System.Security.Claims;
using System.Text.Json;
using CentroEducativo.Identity.Api.Controllers;
using CentroEducativo.Identity.Api.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using CentroEducativo.Identity.Api.Infrastructure.Security.Jwt;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;


namespace CentroEducativo.Identity.Api.Tests.Controllers;

public sealed class SessionControllerTests
{
    private const string CorrelationId =
        "session-controller-test-correlation";

    [Fact]
    public void GetCurrentSession_ClaimsValidos_DebeRetornarSesion()
    {
        var controller = CreateController(
            new[]
            {
                new Claim(
                    ClaimTypes.NameIdentifier,
                    "usuario-prueba-id"),
                new Claim(
                    ClaimTypes.Name,
                    "maestro.prueba"),
                new Claim(
                    ClaimTypes.Role,
                    ApplicationRoles.Teacher),
                new Claim(
                    "role",
                    ApplicationRoles.Director),
                new Claim(
                    ClaimTypes.Role,
                    ApplicationRoles.Teacher),
                new Claim("amr", "mfa"),
                new Claim("amr", "mfa")
            });

        var actionResult =
            controller.GetCurrentSession();

        var response =
            Assert.IsType<OkObjectResult>(actionResult);

        Assert.Equal(
            StatusCodes.Status200OK,
            response.StatusCode.GetValueOrDefault());

        using var document =
            SerializeResponse(response.Value);

        var root = document.RootElement;

        Assert.True(
            root.GetProperty("authenticated")
                .GetBoolean());

        Assert.Equal(
            "usuario-prueba-id",
            root.GetProperty("userId")
                .GetString());

        Assert.Equal(
            "maestro.prueba",
            root.GetProperty("userName")
                .GetString());

        var roles = root.GetProperty("roles")
            .EnumerateArray()
            .Select(element => element.GetString())
            .ToArray();

        Assert.Equal(
            new[]
            {
                ApplicationRoles.Director,
                ApplicationRoles.Teacher
            },
            roles);

        var authenticationMethods =
            root.GetProperty("authenticationMethods")
                .EnumerateArray()
                .Select(element => element.GetString())
                .ToArray();

        Assert.Equal(
            new[]
            {
                "mfa"
            },
            authenticationMethods);

        Assert.Equal(
            CorrelationId,
            root.GetProperty("correlationId")
                .GetString());
    }

    [Fact]
    public void GetCurrentSession_ClaimsAlternativos_DebeUsarSubYName()
    {
        var controller = CreateController(
            new[]
            {
                new Claim("sub", "sub-prueba-id"),
                new Claim("name", "usuario.alternativo"),
                new Claim(
                    "role",
                    ApplicationRoles.Teacher),
                new Claim("amr", "mfa")
            });

        var actionResult =
            controller.GetCurrentSession();

        var response =
            Assert.IsType<OkObjectResult>(actionResult);

        using var document =
            SerializeResponse(response.Value);

        var root = document.RootElement;

        Assert.True(
            root.GetProperty("authenticated")
                .GetBoolean());

        Assert.Equal(
            "sub-prueba-id",
            root.GetProperty("userId")
                .GetString());

        Assert.Equal(
            "usuario.alternativo",
            root.GetProperty("userName")
                .GetString());
    }

    [Fact]
    public void GetAdministratorAccess_DebeRetornarDatosEsperados()
    {
        var controller = CreateController(
            new[]
            {
                new Claim(
                    ClaimTypes.NameIdentifier,
                    "administrador-id"),
                new Claim(
                    ClaimTypes.Name,
                    "administrador.inicial"),
                new Claim(
                    ClaimTypes.Role,
                    ApplicationRoles.Administrator),
                new Claim("amr", "mfa")
            });

        var actionResult =
            controller.GetAdministratorAccess();

        var response =
            Assert.IsType<OkObjectResult>(actionResult);

        Assert.Equal(
            StatusCodes.Status200OK,
            response.StatusCode.GetValueOrDefault());

        using var document =
            SerializeResponse(response.Value);

        var root = document.RootElement;

        Assert.Equal(
            "authorized",
            root.GetProperty("status")
                .GetString());

        Assert.Equal(
            ApplicationRoles.Administrator,
            root.GetProperty("requiredRole")
                .GetString());

        Assert.Equal(
            "administrador.inicial",
            root.GetProperty("userName")
                .GetString());

        Assert.Equal(
            CorrelationId,
            root.GetProperty("correlationId")
                .GetString());
    }

    [Fact]
    public void GetCurrentSession_DebeRequerirAutenticacion()
    {
        var method = GetControllerMethod(
            nameof(SessionController.GetCurrentSession));

        var authorizeAttribute = Assert.Single(
            method.GetCustomAttributes<
                AuthorizeAttribute>(
                    inherit: true));

        Assert.True(
            string.IsNullOrWhiteSpace(
                authorizeAttribute.Roles));
    }

    [Fact]
    public void GetAdministratorAccess_DebeRequerirAdministrador()
    {
        var method = GetControllerMethod(
            nameof(
                SessionController
                    .GetAdministratorAccess));

        var authorizeAttribute = Assert.Single(
            method.GetCustomAttributes<
                AuthorizeAttribute>(
                    inherit: true));

        Assert.Equal(
            ApplicationRoles.Administrator,
            authorizeAttribute.Roles);
    }

    [Fact]
    public void SessionController_DebeDeshabilitarCache()
    {
        var responseCacheAttribute = Assert.Single(
            typeof(SessionController)
                .GetCustomAttributes<
                    ResponseCacheAttribute>(
                    inherit: true));

        Assert.True(responseCacheAttribute.NoStore);

        Assert.Equal(
            ResponseCacheLocation.None,
            responseCacheAttribute.Location);
    }

    private static SessionController CreateController(
        IEnumerable<Claim> claims)
    {
        var identity = new ClaimsIdentity(
            claims,
            authenticationType: "TestAuthentication",
            nameType: ClaimTypes.Name,
            roleType: ClaimTypes.Role);

        var httpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(identity),
            TraceIdentifier = CorrelationId
        };

        return new SessionController
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = httpContext
            }
        };
    }

    private static MethodInfo GetControllerMethod(
        string methodName)
    {
        return typeof(SessionController)
            .GetMethod(methodName)
            ?? throw new InvalidOperationException(
                $"No se encontró el método {methodName}.");
    }

    private static JsonDocument SerializeResponse(
        object? value)
    {
        ArgumentNullException.ThrowIfNull(value);

        var json = JsonSerializer.Serialize(
            value,
            value.GetType());

        return JsonDocument.Parse(json);
    }
}