
using System.Security.Claims;
using CentroEducativo.Identity.Api.Controllers;
using CentroEducativo.Identity.Api.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Xunit;

namespace CentroEducativo.Identity.Api.Tests.Controllers;

public sealed class UserEmailControllerTests
{
    [Fact]
    public async Task UpdateEmail_AdministradorSinMfa_DebeRetornarForbid()
    {
        var controller = CrearControlador(conMfa: false);

        var resultado = await controller.UpdateEmail(
            Guid.NewGuid(),
            new UpdateUserEmailRequest("prueba@example.com"),
            CancellationToken.None);

        Assert.IsType<ForbidResult>(resultado);
    }

    [Fact]
    public async Task UpdateEmail_AdministradorConMfaEIdVacio_DebeRetornarBadRequest()
    {
        var controller = CrearControlador(conMfa: true);

        var resultado = await controller.UpdateEmail(
            Guid.Empty,
            new UpdateUserEmailRequest("prueba@example.com"),
            CancellationToken.None);

        Assert.IsType<BadRequestObjectResult>(resultado);
    }

    [Fact]
    public void Controlador_DebeExigirRolAdministrador()
    {
        var atributos = typeof(UserEmailController)
            .GetCustomAttributes(
                typeof(AuthorizeAttribute),
                inherit: true);

        var atributo = Assert.IsType<AuthorizeAttribute>(
            Assert.Single(atributos));

        Assert.Equal(
            ApplicationRoles.Administrator,
            atributo.Roles);
    }

    private static UserEmailController CrearControlador(bool conMfa)
    {
        var claims = new List<Claim>
        {
            new(
                ClaimTypes.NameIdentifier,
                Guid.NewGuid().ToString()),

            new(
                ClaimTypes.Role,
                ApplicationRoles.Administrator)
        };

        if (conMfa)
        {
            claims.Add(new Claim("amr", "mfa"));
        }

        var identidad = new ClaimsIdentity(
            claims,
            authenticationType: "TestAuthentication");

        var contexto = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(identidad)
        };

        return new UserEmailController(
            userManager: null!,
            dbContext: null!,
            auditOutboxService: null!)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = contexto
            }
        };
    }
}
