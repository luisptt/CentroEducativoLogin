using System.Diagnostics;

namespace CentroEducativo.Identity.Api.Middleware;

public sealed class CorrelationIdMiddleware
{
    public const string HeaderName = "X-Correlation-ID";

    private const int MaximumLength = 64;

    private readonly RequestDelegate _next;
    private readonly ILogger<CorrelationIdMiddleware> _logger;

    public CorrelationIdMiddleware(
        RequestDelegate next,
        ILogger<CorrelationIdMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        string suppliedCorrelationId =
            context.Request.Headers[HeaderName].ToString();

        string correlationId =
            IsValid(suppliedCorrelationId)
                ? suppliedCorrelationId
                : ActivityTraceId.CreateRandom().ToString();

        context.TraceIdentifier = correlationId;
        context.Response.Headers[HeaderName] = correlationId;

        Activity.Current?.SetTag(
            "correlation.id",
            correlationId);

        using IDisposable? logScope =
            _logger.BeginScope(
                new Dictionary<string, object>
                {
                    ["CorrelationId"] = correlationId
                });

        await _next(context);
    }

    private static bool IsValid(string value)
    {
        return value.Length is > 0 and <= MaximumLength &&
               value.All(IsAllowedCharacter);
    }

    private static bool IsAllowedCharacter(char character)
    {
        return character is >= 'a' and <= 'z' ||
               character is >= 'A' and <= 'Z' ||
               character is >= '0' and <= '9' ||
               character is '-' or '_' or '.';
    }
}