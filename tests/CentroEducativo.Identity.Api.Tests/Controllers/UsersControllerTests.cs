using System.Reflection;
using System.Text;
using CentroEducativo.Identity.Api.Application.Abstractions.Identity;
using CentroEducativo.Identity.Api.Application.Security;
using CentroEducativo.Identity.Api.Application.Users;
using CentroEducativo.Identity.Api.Contracts.Users;
using CentroEducativo.Identity.Api.Controllers;
using CentroEducativo.Identity.Api.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace CentroEducativo.Identity.Api.Tests.Controllers;

public sealed class UsersControllerTests
{
    private const string CorrelationId =
        "users-controller-test-correlation";

    [Fact]
    public async Task Register_DatosValidos_DebeRetornar201()
    {
        var userId = Guid.NewGuid();

        var service = new StubUserRegistrationService(
            RegisterUserResult.Success(userId));

        var controller = CreateController(service);
        var request = CreateValidRequest();

        var cancellationToken =
            new CancellationTokenSource().Token;

        var actionResult = await controller.Register(
            request,
            cancellationToken);

        var response =
            Assert.IsType<ObjectResult>(actionResult);

        Assert.Equal(
            StatusCodes.Status201Created,
            response.StatusCode.GetValueOrDefault());

        Assert.NotNull(response.Value);

        var userIdProperty = response.Value
            .GetType()
            .GetProperty("userId");

        Assert.NotNull(userIdProperty);

        var returnedUserId =
            userIdProperty.GetValue(response.Value);

        Assert.Equal(
            userId,
            Assert.IsType<Guid>(returnedUserId));

        Assert.NotNull(service.Command);
        Assert.Equal(request.Nombres, service.Command.Nombres);
        Assert.Equal(
            request.Apellidos,
            service.Command.Apellidos);
        Assert.Equal(
            request.UserName,
            service.Command.UserName);
        Assert.Equal(
            request.PhoneNumber,
            service.Command.PhoneNumber);
        Assert.Equal(request.Password, service.Command.Password);
        Assert.Equal(
            request.PasswordConfirmation,
            service.Command.PasswordConfirmation);
        Assert.Equal(request.Role, service.Command.Role);
        Assert.Same(
            request.Document,
            service.Command.Document);

        Assert.Equal(
            cancellationToken,
            service.CapturedCancellationToken);

        Assert.Equal(
            "no-store, no-cache",
            controller.Response.Headers
                .CacheControl
                .ToString());

        Assert.Equal(
            "no-cache",
            controller.Response.Headers
                .Pragma
                .ToString());
    }

    [Fact]
    public async Task Register_DatosInvalidos_DebeRetornar400()
    {
        var service = new StubUserRegistrationService(
            RegisterUserResult.Failure(
                new RegistrationError(
                    "Document.InvalidSignature",
                    "La firma del documento no es válida.")));

        var controller = CreateController(service);

        var actionResult = await controller.Register(
            CreateValidRequest(),
            CancellationToken.None);

        var response =
            Assert.IsType<ObjectResult>(actionResult);

        Assert.Equal(
            StatusCodes.Status400BadRequest,
            response.StatusCode.GetValueOrDefault());

        var problemDetails =
            Assert.IsType<ValidationProblemDetails>(
                response.Value);

        Assert.Equal(
            StatusCodes.Status400BadRequest,
            problemDetails.Status.GetValueOrDefault());

        Assert.Equal(
            "La firma del documento no es válida.",
            Assert.Single(
                problemDetails.Errors[
                    "Document.InvalidSignature"]));

        Assert.Equal(
            "Registration.ValidationFailed",
            Assert.IsType<string>(
                problemDetails.Extensions["code"]));

        Assert.Equal(
            CorrelationId,
            Assert.IsType<string>(
                problemDetails.Extensions[
                    "correlationId"]));

        Assert.Contains(
            "application/problem+json",
            response.ContentTypes);
    }

    [Fact]
    public async Task Register_UsuarioDuplicado_DebeRetornar409()
    {
        var service = new StubUserRegistrationService(
            RegisterUserResult.Failure(
                new RegistrationError(
                    "UserName.AlreadyExists",
                    "El nombre de usuario ya está registrado.")));

        var controller = CreateController(service);

        var actionResult = await controller.Register(
            CreateValidRequest(),
            CancellationToken.None);

        var response =
            Assert.IsType<ObjectResult>(actionResult);

        Assert.Equal(
            StatusCodes.Status409Conflict,
            response.StatusCode.GetValueOrDefault());

        var problemDetails =
            Assert.IsType<ValidationProblemDetails>(
                response.Value);

        Assert.Equal(
            StatusCodes.Status409Conflict,
            problemDetails.Status.GetValueOrDefault());

        Assert.Equal(
            "Registration.UserNameConflict",
            Assert.IsType<string>(
                problemDetails.Extensions["code"]));
    }

    [Fact]
    public void UsersController_DebeExigirRolAdministrador()
    {
        var authorizeAttribute = Assert.Single(
            typeof(UsersController)
                .GetCustomAttributes<AuthorizeAttribute>(
                    inherit: true));

        Assert.Equal(
            ApplicationRoles.Administrator,
            authorizeAttribute.Roles);
    }

    [Fact]
    public void Register_DebeUsarRateLimitDeRegistro()
    {
        var method = typeof(UsersController)
            .GetMethod(nameof(UsersController.Register));

        Assert.NotNull(method);

        var rateLimitAttribute = Assert.Single(
            method.GetCustomAttributes<
                EnableRateLimitingAttribute>(
                    inherit: true));

        Assert.Equal(
            RateLimitPolicyNames.Registration,
            rateLimitAttribute.PolicyName);
    }

    private static UsersController CreateController(
        IUserRegistrationService service)
    {
        var httpContext = new DefaultHttpContext
        {
            TraceIdentifier = CorrelationId
        };

        httpContext.Request.Path = "/api/users";

        return new UsersController(service)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = httpContext
            }
        };
    }

    private static RegisterUserRequest CreateValidRequest()
    {
        var bytes = Encoding.ASCII.GetBytes(
            "%PDF-1.7\nDocumento de prueba\n%%EOF");

        var stream = new MemoryStream(bytes);

        var document = new FormFile(
            stream,
            0,
            stream.Length,
            "Document",
            "documento-prueba.pdf")
        {
            Headers = new HeaderDictionary(),
            ContentType = "application/pdf"
        };

        return new RegisterUserRequest
        {
            Nombres = "Usuario",
            Apellidos = "Maestro Prueba",
            UserName = "maestro.prueba",
            PhoneNumber = "55555555",
            Password = "Prueba!Segura2026#",
            PasswordConfirmation = "Prueba!Segura2026#",
            Role = ApplicationRoles.Teacher,
            Document = document
        };
    }

    private sealed class StubUserRegistrationService
        : IUserRegistrationService
    {
        private readonly RegisterUserResult _result;

        public StubUserRegistrationService(
            RegisterUserResult result)
        {
            _result = result;
        }

        public RegisterUserCommand? Command { get; private set; }

        public CancellationToken CapturedCancellationToken
        {
            get;
            private set;
        }

        public Task<RegisterUserResult> RegisterAsync(
            RegisterUserCommand command,
            CancellationToken cancellationToken = default)
        {
            Command = command;
            CapturedCancellationToken = cancellationToken;

            return Task.FromResult(_result);
        }
    }
}