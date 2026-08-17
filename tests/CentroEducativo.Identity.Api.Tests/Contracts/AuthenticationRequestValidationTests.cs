using CentroEducativo.Identity.Api.Contracts.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace CentroEducativo.Identity.Api.Tests.Contracts;

public sealed class AuthenticationRequestValidationTests
{
    private static readonly string ValidChallengeToken =
        new string('A', 128);

    [Fact]
    public void PasswordLoginRequest_ModeloValido_DebeSerValido()
    {
        var request = new PasswordLoginRequest(
            "administrador.inicial",
            "Clave-Segura_2026!");

        var modelState = Validate(request);

        Assert.True(modelState.IsValid);
    }

    [Fact]
    public void PasswordLoginRequest_ModeloVacio_DebeSerInvalido()
    {
        var request = new PasswordLoginRequest(
            string.Empty,
            string.Empty);

        var modelState = Validate(request);

        Assert.False(modelState.IsValid);
    }

    [Fact]
    public void AuthenticatorSetupRequest_ModeloValido_DebeSerValido()
    {
        var request = new AuthenticatorSetupRequest(
            ValidChallengeToken);

        var modelState = Validate(request);

        Assert.True(modelState.IsValid);
    }

    [Fact]
    public void AuthenticatorSetupRequest_ModeloVacio_DebeSerInvalido()
    {
        var request = new AuthenticatorSetupRequest(
            string.Empty);

        var modelState = Validate(request);

        Assert.False(modelState.IsValid);
    }

    [Fact]
    public void MfaVerificationRequest_ModeloValido_DebeSerValido()
    {
        var request = new MfaVerificationRequest(
            ValidChallengeToken,
            "123456");

        var modelState = Validate(request);

        Assert.True(modelState.IsValid);
    }

    [Fact]
    public void MfaVerificationRequest_ModeloVacio_DebeSerInvalido()
    {
        var request = new MfaVerificationRequest(
            string.Empty,
            string.Empty);

        var modelState = Validate(request);

        Assert.False(modelState.IsValid);
    }

    private static ModelStateDictionary Validate(
        object model)
    {
        var services = new ServiceCollection();

        services.AddLogging();
        services.AddControllers();

        using var serviceProvider =
            services.BuildServiceProvider();

        var modelState =
            new ModelStateDictionary();

        var httpContext =
            new DefaultHttpContext
            {
                RequestServices = serviceProvider
            };

        var actionContext =
            new ActionContext(
                httpContext,
                new RouteData(),
                new ActionDescriptor(),
                modelState);

        var validator =
            serviceProvider.GetRequiredService<
                IObjectModelValidator>();

        validator.Validate(
            actionContext,
            validationState: null,
            prefix: string.Empty,
            model: model);

        return modelState;
    }
}