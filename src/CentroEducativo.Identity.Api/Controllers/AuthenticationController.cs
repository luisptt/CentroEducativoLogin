using CentroEducativo.Identity.Api.Application.Abstractions.Authentication;
using CentroEducativo.Identity.Api.Application.Authentication;
using CentroEducativo.Identity.Api.Application.Security;
using CentroEducativo.Identity.Api.Contracts.Authentication;
using CentroEducativo.Identity.Api.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace CentroEducativo.Identity.Api.Controllers;

[ApiController]
[AllowAnonymous]
[Route("api/authentication")]
[Consumes("application/json")]
[Produces("application/json")]
[ResponseCache(
    Location = ResponseCacheLocation.None,
    NoStore = true)]
public sealed class AuthenticationController
    : ControllerBase
{
    private readonly IPasswordLoginService
        _passwordLoginService;

    private readonly IAuthenticatorSetupService
        _authenticatorSetupService;

    private readonly IMfaVerificationService
        _mfaVerificationService;

    private readonly ILogger<AuthenticationController>
        _logger;

    public AuthenticationController(
        IPasswordLoginService passwordLoginService,
        IAuthenticatorSetupService authenticatorSetupService,
        IMfaVerificationService mfaVerificationService,
        ILogger<AuthenticationController> logger)
    {
        _passwordLoginService =
            passwordLoginService;

        _authenticatorSetupService =
            authenticatorSetupService;

        _mfaVerificationService =
            mfaVerificationService;

        _logger = logger;
    }

    [HttpPost("password")]
    [EnableRateLimiting(
        RateLimitPolicyNames.Login)]
    [ProducesResponseType(
        typeof(PasswordLoginResponse),
        StatusCodes.Status200OK)]
    [ProducesResponseType(
        typeof(ValidationProblemDetails),
        StatusCodes.Status400BadRequest)]
    [ProducesResponseType(
        typeof(ProblemDetails),
        StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(
        StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(
        typeof(ProblemDetails),
        StatusCodes.Status500InternalServerError)]
    public async Task<
        ActionResult<PasswordLoginResponse>>
        BeginPasswordLoginAsync(
            [FromBody] PasswordLoginRequest request,
            CancellationToken cancellationToken)
    {
        var result =
            await _passwordLoginService.BeginAsync(
                new PasswordLoginCommand(
                    request.UserName,
                    request.Password),
                cancellationToken);

        if (!result.CredentialsAccepted)
        {
            return AuthenticationFailure();
        }

        if (result.ChallengePurpose is null
            || string.IsNullOrWhiteSpace(
                result.ChallengeToken)
            || result.ChallengeExpiresAtUtc is null)
        {
            return UnexpectedResult(
                "password-login");
        }

        var challengePurpose =
            MapChallengePurpose(
                result.ChallengePurpose.Value);

        if (challengePurpose is null)
        {
            return UnexpectedResult(
                "password-login-purpose");
        }

        return Ok(
            new PasswordLoginResponse(
                challengePurpose,
                result.ChallengeToken,
                result.ChallengeExpiresAtUtc.Value));
    }

    [HttpPost("authenticator/setup")]
    [EnableRateLimiting(
        RateLimitPolicyNames.Mfa)]
    [ProducesResponseType(
        typeof(AuthenticatorSetupResponse),
        StatusCodes.Status200OK)]
    [ProducesResponseType(
        typeof(ValidationProblemDetails),
        StatusCodes.Status400BadRequest)]
    [ProducesResponseType(
        typeof(ProblemDetails),
        StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(
        StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(
        typeof(ProblemDetails),
        StatusCodes.Status500InternalServerError)]
    public async Task<
        ActionResult<AuthenticatorSetupResponse>>
        PrepareAuthenticatorAsync(
            [FromBody] AuthenticatorSetupRequest request,
            CancellationToken cancellationToken)
    {
        var result =
            await _authenticatorSetupService.PrepareAsync(
                new AuthenticatorSetupCommand(
                    request.ChallengeToken),
                cancellationToken);

        if (!result.Succeeded)
        {
            return AuthenticationFailure();
        }

        if (string.IsNullOrWhiteSpace(
                result.SharedKey)
            || string.IsNullOrWhiteSpace(
                result.AuthenticatorUri)
            || result.ChallengeExpiresAtUtc is null)
        {
            return UnexpectedResult(
                "authenticator-setup");
        }

        return Ok(
            new AuthenticatorSetupResponse(
                result.SharedKey,
                result.AuthenticatorUri,
                result.ChallengeExpiresAtUtc.Value));
    }

    [HttpPost("mfa/verify")]
    [EnableRateLimiting(
        RateLimitPolicyNames.Mfa)]
    [ProducesResponseType(
        typeof(AuthenticationTokenResponse),
        StatusCodes.Status200OK)]
    [ProducesResponseType(
        typeof(ValidationProblemDetails),
        StatusCodes.Status400BadRequest)]
    [ProducesResponseType(
        typeof(ProblemDetails),
        StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(
        StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(
        typeof(ProblemDetails),
        StatusCodes.Status500InternalServerError)]
    public async Task<
        ActionResult<AuthenticationTokenResponse>>
        VerifyMfaAsync(
            [FromBody] MfaVerificationRequest request,
            CancellationToken cancellationToken)
    {
        var result =
            await _mfaVerificationService.VerifyAsync(
                new MfaVerificationCommand(
                    request.ChallengeToken,
                    request.Code),
                cancellationToken);

        if (!result.Succeeded)
        {
            return AuthenticationFailure();
        }

        if (string.IsNullOrWhiteSpace(
                result.AccessToken)
            || result.AccessTokenExpiresAtUtc is null
            || string.IsNullOrWhiteSpace(
                result.RefreshToken)
            || result.RefreshTokenExpiresAtUtc is null)
        {
            return UnexpectedResult(
                "mfa-verification");
        }

        return Ok(
            new AuthenticationTokenResponse(
                TokenType: "Bearer",
                AccessToken:
                    result.AccessToken,
                AccessTokenExpiresAtUtc:
                    result.AccessTokenExpiresAtUtc.Value,
                RefreshToken:
                    result.RefreshToken,
                RefreshTokenExpiresAtUtc:
                    result.RefreshTokenExpiresAtUtc.Value));
    }

    private ObjectResult AuthenticationFailure()
    {
        var problemDetails = new ProblemDetails
        {
            Status =
                StatusCodes.Status401Unauthorized,

            Title =
                "No fue posible completar "
                + "la autenticación.",

            Type =
                "https://www.rfc-editor.org/rfc/"
                + "rfc9110.html#name-401-unauthorized"
        };

        problemDetails.Extensions["code"] =
            "Authentication.Failed";

        problemDetails.Extensions["correlationId"] =
            HttpContext.TraceIdentifier;

        return StatusCode(
            StatusCodes.Status401Unauthorized,
            problemDetails);
    }

    private ObjectResult UnexpectedResult(
        string operation)
    {
        _logger.LogError(
            "El servicio de autenticación devolvió "
            + "un resultado inconsistente para "
            + "{Operation}. CorrelationId: "
            + "{CorrelationId}.",
            operation,
            HttpContext.TraceIdentifier);

        var problemDetails = new ProblemDetails
        {
            Status =
                StatusCodes.Status500InternalServerError,

            Title =
                "No fue posible completar "
                + "la solicitud."
        };

        problemDetails.Extensions["code"] =
            "Authentication.Unavailable";

        problemDetails.Extensions["correlationId"] =
            HttpContext.TraceIdentifier;

        return StatusCode(
            StatusCodes.Status500InternalServerError,
            problemDetails);
    }

    private static string? MapChallengePurpose(
        MfaChallengePurpose purpose)
    {
        return purpose switch
        {
            MfaChallengePurpose.SetupAuthenticator =>
                "setupAuthenticator",

            MfaChallengePurpose.VerifyAuthenticator =>
                "verifyAuthenticator",

            _ => null
        };
    }
}