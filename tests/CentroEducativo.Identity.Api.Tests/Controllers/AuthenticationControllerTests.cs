using System.Reflection;
using System.Text.Json;
using CentroEducativo.Identity.Api.Application.Abstractions.Authentication;
using CentroEducativo.Identity.Api.Application.Authentication;
using CentroEducativo.Identity.Api.Application.Security;
using CentroEducativo.Identity.Api.Contracts.Authentication;
using CentroEducativo.Identity.Api.Controllers;
using CentroEducativo.Identity.Api.Domain.Enums;
using CentroEducativo.Identity.Api.Infrastructure.Security.Jwt;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;

namespace CentroEducativo.Identity.Api.Tests.Controllers;

public sealed class AuthenticationControllerTests
{
    private const string CorrelationId =
        "controller-test-correlation-id";

    private static readonly DateTimeOffset TestTime =
        new(
            2026,
            8,
            16,
            12,
            0,
            0,
            TimeSpan.Zero);

    [Theory]
    [InlineData(
        MfaChallengePurpose.SetupAuthenticator,
        "setupAuthenticator")]
    [InlineData(
        MfaChallengePurpose.VerifyAuthenticator,
        "verifyAuthenticator")]
    public async Task BeginPasswordLoginAsync_ResultadoValido_DebeMapearDesafio(
        MfaChallengePurpose purpose,
        string expectedPurpose)
    {
        var expiresAtUtc =
            TestTime.AddMinutes(5);

        var passwordService =
            new StubPasswordLoginService(
                new PasswordLoginResult(
                    CredentialsAccepted: true,
                    ChallengePurpose: purpose,
                    ChallengeToken:
                        "challenge-token",
                    ChallengeExpiresAtUtc:
                        expiresAtUtc,
                    Errors:
                        Array.Empty<AuthenticationError>()));

        var controller =
            CreateController(
                passwordLoginService:
                    passwordService);

        using var cancellationTokenSource =
            new CancellationTokenSource();

        var actionResult =
            await controller.BeginPasswordLoginAsync(
                new PasswordLoginRequest(
                    "ana.lopez",
                    "Clave-Segura_2026!"),
                cancellationTokenSource.Token);

        var okResult =
            Assert.IsType<OkObjectResult>(
                actionResult.Result);

        var response =
            Assert.IsType<PasswordLoginResponse>(
                okResult.Value);

        Assert.Equal(
            StatusCodes.Status200OK,
            okResult.StatusCode);

        Assert.Equal(
            expectedPurpose,
            response.ChallengePurpose);

        Assert.Equal(
            "challenge-token",
            response.ChallengeToken);

        Assert.Equal(
            expiresAtUtc,
            response.ChallengeExpiresAtUtc);

        var command =
            Assert.IsType<PasswordLoginCommand>(
                passwordService.LastCommand);

        Assert.Equal(
            "ana.lopez",
            command.UserName);

        Assert.Equal(
            "Clave-Segura_2026!",
            command.Password);

        Assert.Equal(
            cancellationTokenSource.Token,
            passwordService.LastCancellationToken);
    }

    [Fact]
    public async Task BeginPasswordLoginAsync_Fallo_DebeResponder401Generico()
    {
        const string internalDescription =
            "INTERNAL-USER-NOT-FOUND";

        var passwordService =
            new StubPasswordLoginService(
                PasswordLoginResult.Failure(
                    new AuthenticationError(
                        "Authentication.InvalidCredentials",
                        internalDescription)));

        var controller =
            CreateController(
                passwordLoginService:
                    passwordService);

        var actionResult =
            await controller.BeginPasswordLoginAsync(
                new PasswordLoginRequest(
                    "usuario-inexistente",
                    "Clave-Incorrecta_2026!"),
                CancellationToken.None);

        var problemDetails =
            AssertProblem(
                actionResult,
                StatusCodes.Status401Unauthorized);

        Assert.Equal(
            "Authentication.Failed",
            Assert.IsType<string>(
                problemDetails.Extensions["code"]));

        Assert.Equal(
            CorrelationId,
            Assert.IsType<string>(
                problemDetails.Extensions[
                    "correlationId"]));

        Assert.DoesNotContain(
            internalDescription,
            JsonSerializer.Serialize(
                problemDetails));
    }

    [Fact]
    public async Task BeginPasswordLoginAsync_ResultadoInconsistente_DebeResponder500()
    {
        var passwordService =
            new StubPasswordLoginService(
                new PasswordLoginResult(
                    CredentialsAccepted: true,
                    ChallengePurpose: null,
                    ChallengeToken: null,
                    ChallengeExpiresAtUtc: null,
                    Errors:
                        Array.Empty<AuthenticationError>()));

        var controller =
            CreateController(
                passwordLoginService:
                    passwordService);

        var actionResult =
            await controller.BeginPasswordLoginAsync(
                new PasswordLoginRequest(
                    "ana.lopez",
                    "Clave-Segura_2026!"),
                CancellationToken.None);

        var problemDetails =
            AssertProblem(
                actionResult,
                StatusCodes
                    .Status500InternalServerError);

        Assert.Equal(
            "Authentication.Unavailable",
            Assert.IsType<string>(
                problemDetails.Extensions["code"]));

        Assert.Equal(
            CorrelationId,
            Assert.IsType<string>(
                problemDetails.Extensions[
                    "correlationId"]));
    }

    [Fact]
    public async Task PrepareAuthenticatorAsync_ResultadoValido_DebeDevolverConfiguracion()
    {
        var expiresAtUtc =
            TestTime.AddMinutes(5);

        var setupService =
            new StubAuthenticatorSetupService(
                AuthenticatorSetupResult.Success(
                    sharedKey:
                        "JBSWY3DPEHPK3PXP",
                    authenticatorUri:
                        "otpauth://totp/"
                        + "CentroEducativo:ana.lopez"
                        + "?secret=JBSWY3DPEHPK3PXP",
                    challengeExpiresAtUtc:
                        expiresAtUtc));

        var controller =
            CreateController(
                authenticatorSetupService:
                    setupService);

        using var cancellationTokenSource =
            new CancellationTokenSource();

        var actionResult =
            await controller.PrepareAuthenticatorAsync(
                new AuthenticatorSetupRequest(
                    "setup-challenge-token"),
                cancellationTokenSource.Token);

        var okResult =
            Assert.IsType<OkObjectResult>(
                actionResult.Result);

        var response =
            Assert.IsType<
                AuthenticatorSetupResponse>(
                okResult.Value);

        Assert.Equal(
            "JBSWY3DPEHPK3PXP",
            response.SharedKey);

        Assert.StartsWith(
            "otpauth://totp/",
            response.AuthenticatorUri);

        Assert.Equal(
            expiresAtUtc,
            response.ChallengeExpiresAtUtc);

        var command =
            Assert.IsType<AuthenticatorSetupCommand>(
                setupService.LastCommand);

        Assert.Equal(
            "setup-challenge-token",
            command.ChallengeToken);

        Assert.Equal(
            cancellationTokenSource.Token,
            setupService.LastCancellationToken);
    }

    [Fact]
    public async Task PrepareAuthenticatorAsync_DesafioInvalido_DebeResponder401Generico()
    {
        const string internalDescription =
            "INTERNAL-SETUP-CHALLENGE-FAILURE";

        var setupService =
            new StubAuthenticatorSetupService(
                AuthenticatorSetupResult.Failure(
                    new AuthenticationError(
                        "Mfa.InvalidCodeOrChallenge",
                        internalDescription)));

        var controller =
            CreateController(
                authenticatorSetupService:
                    setupService);

        var actionResult =
            await controller.PrepareAuthenticatorAsync(
                new AuthenticatorSetupRequest(
                    "invalid-challenge"),
                CancellationToken.None);

        var problemDetails =
            AssertProblem(
                actionResult,
                StatusCodes.Status401Unauthorized);

        Assert.Equal(
            "Authentication.Failed",
            Assert.IsType<string>(
                problemDetails.Extensions["code"]));

        Assert.DoesNotContain(
            internalDescription,
            JsonSerializer.Serialize(
                problemDetails));
    }

    [Fact]
    public async Task VerifyMfaAsync_ResultadoValido_DebeDevolverTokens()
    {
        // Los tokens deben tener una fecha futura para
        // que pueda emitirse una cookie no expirada.
        var now = DateTimeOffset.UtcNow;

        var accessExpiresAtUtc =
            now.AddMinutes(10);

        var refreshExpiresAtUtc =
            now.AddDays(7);

        var verificationService =
            new StubMfaVerificationService(
                new MfaVerificationResult(
                    Succeeded: true,
                    AccessToken:
                        "access-token",
                    AccessTokenExpiresAtUtc:
                        accessExpiresAtUtc,
                    RefreshToken:
                        "refresh-token",
                    RefreshTokenExpiresAtUtc:
                        refreshExpiresAtUtc,
                    Errors:
                        Array.Empty<AuthenticationError>()));

        var controller =
            CreateController(
                mfaVerificationService:
                    verificationService);

        using var cancellationTokenSource =
            new CancellationTokenSource();

        var actionResult =
            await controller.VerifyMfaAsync(
                new MfaVerificationRequest(
                    "verification-challenge",
                    "123-456"),
                cancellationTokenSource.Token);

        var okResult =
            Assert.IsType<OkObjectResult>(
                actionResult.Result);

        var response =
            Assert.IsType<
                AuthenticationTokenResponse>(
                okResult.Value);

        Assert.Equal(
            "Bearer",
            response.TokenType);

        Assert.Equal(
            "access-token",
            response.AccessToken);

        Assert.Equal(
            accessExpiresAtUtc,
            response.AccessTokenExpiresAtUtc);

        // El Refresh Token no debe exponerse en JSON.
        var json = JsonSerializer.Serialize(
            response,
            new JsonSerializerOptions(
                JsonSerializerDefaults.Web));

        Assert.DoesNotContain(
            "refreshToken",
            json);

        Assert.DoesNotContain(
            "refresh-token",
            json);

        // Debe viajar exclusivamente en una cookie.
        var cookieHeader =
            controller.HttpContext.Response.Headers[
                "Set-Cookie"].ToString();

        Assert.Contains(
            $"{RefreshSessionCookie.Name}=refresh-token",
            cookieHeader);

        var normalizedCookie =
            cookieHeader.ToLowerInvariant();

        Assert.Contains(
            "httponly",
            normalizedCookie);

        Assert.Contains(
            "secure",
            normalizedCookie);

        Assert.Contains(
            "samesite=strict",
            normalizedCookie);

        Assert.Contains(
            "path=/api/authentication",
            normalizedCookie);

        var command =
            Assert.IsType<MfaVerificationCommand>(
                verificationService.LastCommand);

        Assert.Equal(
            "verification-challenge",
            command.ChallengeToken);

        Assert.Equal(
            "123-456",
            command.Code);

        Assert.Equal(
            cancellationTokenSource.Token,
            verificationService
                .LastCancellationToken);
    }

    [Theory]
    [InlineData(
        "https://sitio-no-autorizado.example",
        "1")]
    [InlineData(
        "https://localhost",
        "")]
    public async Task VerifyMfaAsync_OrigenOEncabezadoInvalido_DebeRechazarAntesDeMfa(
        string origin,
        string marker)
    {
        var verificationService =
            new StubMfaVerificationService(
                MfaVerificationResult.Failure(
                    new AuthenticationError(
                        "Test.Failure",
                        "Test failure.")));

        var controller =
            CreateController(
                mfaVerificationService:
                    verificationService);

        controller.HttpContext.Request.Headers[
            "Origin"] = origin;

        controller.HttpContext.Request.Headers[
            "X-Centro-Session-Request"] = marker;

        var actionResult =
            await controller.VerifyMfaAsync(
                new MfaVerificationRequest(
                    "challenge-token",
                    "123456"),
                CancellationToken.None);

        var forbidden =
            Assert.IsType<StatusCodeResult>(
                actionResult.Result);

        Assert.Equal(
            StatusCodes.Status403Forbidden,
            forbidden.StatusCode);

        // No debe consumirse el desafio MFA.
        Assert.Null(
            verificationService.LastCommand);

        Assert.False(
            controller.HttpContext.Response.Headers
                .ContainsKey("Set-Cookie"));
    }

    [Fact]
    public async Task VerifyMfaAsync_CodigoInvalido_DebeResponder401Generico()
    {
        const string internalDescription =
            "INTERNAL-MFA-FAILURE";

        var verificationService =
            new StubMfaVerificationService(
                MfaVerificationResult.Failure(
                    new AuthenticationError(
                        "Mfa.InvalidCodeOrChallenge",
                        internalDescription)));

        var controller =
            CreateController(
                mfaVerificationService:
                    verificationService);

        var actionResult =
            await controller.VerifyMfaAsync(
                new MfaVerificationRequest(
                    "invalid-challenge",
                    "000000"),
                CancellationToken.None);

        var problemDetails =
            AssertProblem(
                actionResult,
                StatusCodes.Status401Unauthorized);

        Assert.Equal(
            "Authentication.Failed",
            Assert.IsType<string>(
                problemDetails.Extensions["code"]));

        Assert.DoesNotContain(
            internalDescription,
            JsonSerializer.Serialize(
                problemDetails));
    }

    [Fact]
    public void Endpoints_DebenTenerPoliticasDeRateLimiting()
    {
        AssertRateLimitPolicy(
            nameof(
                AuthenticationController
                    .BeginPasswordLoginAsync),
            RateLimitPolicyNames.Login);

        AssertRateLimitPolicy(
            nameof(
                AuthenticationController
                    .PrepareAuthenticatorAsync),
            RateLimitPolicyNames.Mfa);

        AssertRateLimitPolicy(
            nameof(
                AuthenticationController
                    .VerifyMfaAsync),
            RateLimitPolicyNames.Mfa);
    }

    [Fact]
    public void Controller_DebeSerAnonimoYNoPermitirCache()
    {
        var controllerType =
            typeof(AuthenticationController);

        Assert.Single(
            controllerType.GetCustomAttributes<
                ApiControllerAttribute>());

        Assert.Single(
            controllerType.GetCustomAttributes<
                AllowAnonymousAttribute>());

        var routeAttribute =
            Assert.Single(
                controllerType.GetCustomAttributes<
                    RouteAttribute>());

        Assert.Equal(
            "api/authentication",
            routeAttribute.Template);

        var responseCacheAttribute =
            Assert.Single(
                controllerType.GetCustomAttributes<
                    ResponseCacheAttribute>());

        Assert.True(
            responseCacheAttribute.NoStore);

        Assert.Equal(
            ResponseCacheLocation.None,
            responseCacheAttribute.Location);
    }

    private static AuthenticationController
        CreateController(
            IPasswordLoginService?
                passwordLoginService = null,
            IAuthenticatorSetupService?
                authenticatorSetupService = null,
            IMfaVerificationService?
                mfaVerificationService = null)
    {
        var controller =
            new AuthenticationController(
                passwordLoginService
                ?? new StubPasswordLoginService(
                    PasswordLoginResult.Failure(
                        new AuthenticationError(
                            "Test.Failure",
                            "Test failure."))),

                authenticatorSetupService
                ?? new StubAuthenticatorSetupService(
                    AuthenticatorSetupResult.Failure(
                        new AuthenticationError(
                            "Test.Failure",
                            "Test failure."))),

                mfaVerificationService
                ?? new StubMfaVerificationService(
                    MfaVerificationResult.Failure(
                        new AuthenticationError(
                            "Test.Failure",
                            "Test failure."))),

                new TestHostEnvironment(),

                new ConfigurationBuilder()
                    .AddInMemoryCollection(
                        new Dictionary<string, string?>
                        {
                            ["Session:AllowedBrowserOrigin"] =
                                "https://localhost"
                        })
                    .Build(),

                NullLogger<
                    AuthenticationController>.Instance);

        controller.ControllerContext =
            new ControllerContext
            {
                HttpContext =
                    new DefaultHttpContext()
            };

        controller.HttpContext.TraceIdentifier =
            CorrelationId;

        controller.HttpContext.Request.Scheme =
            "https";

        controller.HttpContext.Request.Host =
            new HostString("localhost");

        controller.HttpContext.Request.Headers[
            "Origin"] = "https://localhost";

        controller.HttpContext.Request.Headers[
            "X-Centro-Session-Request"] = "1";

        return controller;
    }

    private static ProblemDetails AssertProblem<TResponse>(
        ActionResult<TResponse> actionResult,
        int expectedStatusCode)
    {
        var objectResult =
            Assert.IsType<ObjectResult>(
                actionResult.Result);

        Assert.Equal(
            expectedStatusCode,
            objectResult.StatusCode);

        var problemDetails =
            Assert.IsType<ProblemDetails>(
                objectResult.Value);

        Assert.Equal(
            expectedStatusCode,
            problemDetails.Status);

        return problemDetails;
    }

    private static void AssertRateLimitPolicy(
        string methodName,
        string expectedPolicy)
    {
        var method =
            typeof(AuthenticationController)
                .GetMethod(methodName)
            ?? throw new InvalidOperationException(
                $"No se encontró el método {methodName}.");

        var attribute =
            Assert.Single(
                method.GetCustomAttributes<
                    EnableRateLimitingAttribute>());

        Assert.Equal(
            expectedPolicy,
            attribute.PolicyName);
    }

    private sealed class TestHostEnvironment
        : IHostEnvironment
    {
        public string EnvironmentName { get; set; } =
            Environments.Development;

        public string ApplicationName { get; set; } =
            "CentroEducativo.Tests";

        public string ContentRootPath { get; set; } =
            AppContext.BaseDirectory;

        public IFileProvider ContentRootFileProvider
        {
            get;
            set;
        } = new NullFileProvider();
    }

    private sealed class StubPasswordLoginService
        : IPasswordLoginService
    {
        private readonly PasswordLoginResult _result;

        public StubPasswordLoginService(
            PasswordLoginResult result)
        {
            _result = result;
        }

        public PasswordLoginCommand? LastCommand
        {
            get;
            private set;
        }

        public CancellationToken LastCancellationToken
        {
            get;
            private set;
        }

        public Task<PasswordLoginResult> BeginAsync(
            PasswordLoginCommand command,
            CancellationToken cancellationToken = default)
        {
            LastCommand = command;
            LastCancellationToken =
                cancellationToken;

            return Task.FromResult(_result);
        }
    }

    private sealed class StubAuthenticatorSetupService
        : IAuthenticatorSetupService
    {
        private readonly AuthenticatorSetupResult
            _result;

        public StubAuthenticatorSetupService(
            AuthenticatorSetupResult result)
        {
            _result = result;
        }

        public AuthenticatorSetupCommand? LastCommand
        {
            get;
            private set;
        }

        public CancellationToken LastCancellationToken
        {
            get;
            private set;
        }

        public Task<AuthenticatorSetupResult>
            PrepareAsync(
                AuthenticatorSetupCommand command,
                CancellationToken cancellationToken =
                    default)
        {
            LastCommand = command;
            LastCancellationToken =
                cancellationToken;

            return Task.FromResult(_result);
        }
    }

    private sealed class StubMfaVerificationService
        : IMfaVerificationService
    {
        private readonly MfaVerificationResult
            _result;

        public StubMfaVerificationService(
            MfaVerificationResult result)
        {
            _result = result;
        }

        public MfaVerificationCommand? LastCommand
        {
            get;
            private set;
        }

        public CancellationToken LastCancellationToken
        {
            get;
            private set;
        }

        public Task<MfaVerificationResult> VerifyAsync(
            MfaVerificationCommand command,
            CancellationToken cancellationToken =
                default)
        {
            LastCommand = command;
            LastCancellationToken =
                cancellationToken;

            return Task.FromResult(_result);
        }
    }
}