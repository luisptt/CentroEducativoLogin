using CentroEducativo.Identity.Api.Middleware;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace CentroEducativo.Identity.Api.Tests.Middleware;

public sealed class CorrelationIdMiddlewareTests
{
    [Fact]
    public async Task InvokeAsync_WithValidHeader_PreservesValue()
    {
        var context = new DefaultHttpContext();

        context.Request.Headers[
            CorrelationIdMiddleware.HeaderName] =
            "solicitud-2026_001";

        var middleware = new CorrelationIdMiddleware(
            _ => Task.CompletedTask,
            NullLogger<CorrelationIdMiddleware>.Instance);

        await middleware.InvokeAsync(context);

        Assert.Equal(
            "solicitud-2026_001",
            context.TraceIdentifier);

        Assert.Equal(
            "solicitud-2026_001",
            context.Response.Headers[
                CorrelationIdMiddleware.HeaderName].ToString());
    }

    [Fact]
    public async Task InvokeAsync_WithInvalidHeader_GeneratesSafeValue()
    {
        var context = new DefaultHttpContext();

        context.Request.Headers[
            CorrelationIdMiddleware.HeaderName] =
            "../../valor-invalido";

        var middleware = new CorrelationIdMiddleware(
            _ => Task.CompletedTask,
            NullLogger<CorrelationIdMiddleware>.Instance);

        await middleware.InvokeAsync(context);

        Assert.NotEqual(
            "../../valor-invalido",
            context.TraceIdentifier);

        Assert.Matches(
            "^[a-f0-9]{32}$",
            context.TraceIdentifier);

        Assert.Equal(
            context.TraceIdentifier,
            context.Response.Headers[
                CorrelationIdMiddleware.HeaderName].ToString());
    }
}