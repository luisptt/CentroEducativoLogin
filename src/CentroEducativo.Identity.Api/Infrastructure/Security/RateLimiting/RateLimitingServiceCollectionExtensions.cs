using System.Globalization;
using System.Security.Claims;
using System.Threading.RateLimiting;
using CentroEducativo.Identity.Api.Application.Security;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CentroEducativo.Identity.Api.Infrastructure.Security.RateLimiting;

public static class RateLimitingServiceCollectionExtensions
{
    public static IServiceCollection AddApplicationRateLimiting(
        this IServiceCollection services)
    {
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode =
                StatusCodes.Status429TooManyRequests;

            options.OnRejected = HandleRejectedAsync;

            options.AddPolicy(
                RateLimitPolicyNames.Registration,
                context => CreateFixedWindowPartition(
                    context,
                    RateLimitPolicyNames.Registration,
                    permitLimit: 3,
                    window: TimeSpan.FromMinutes(10)));

            options.AddPolicy(
                RateLimitPolicyNames.Login,
                context => CreateFixedWindowPartition(
                    context,
                    RateLimitPolicyNames.Login,
                    permitLimit: 5,
                    window: TimeSpan.FromMinutes(1)));

            options.AddPolicy(
                RateLimitPolicyNames.Mfa,
                context => CreateFixedWindowPartition(
                    context,
                    RateLimitPolicyNames.Mfa,
                    permitLimit: 5,
                    window: TimeSpan.FromMinutes(1)));

            options.AddPolicy(
                RateLimitPolicyNames.Upload,
                context => CreateFixedWindowPartition(
                    context,
                    RateLimitPolicyNames.Upload,
                    permitLimit: 10,
                    window: TimeSpan.FromMinutes(10)));
        });

        return services;
    }

    private static RateLimitPartition<string>
        CreateFixedWindowPartition(
            HttpContext context,
            string policyName,
            int permitLimit,
            TimeSpan window)
    {
        string partitionKey =
            GetPartitionKey(context, policyName);

        return RateLimitPartition.GetFixedWindowLimiter(
            partitionKey,
            _ => new FixedWindowRateLimiterOptions
            {
                AutoReplenishment = true,
                PermitLimit = permitLimit,
                Window = window,
                QueueLimit = 0,
                QueueProcessingOrder =
                    QueueProcessingOrder.OldestFirst
            });
    }

    private static string GetPartitionKey(
        HttpContext context,
        string policyName)
    {
        string? authenticatedUserId = null;

        if (context.User.Identity?.IsAuthenticated == true)
        {
            authenticatedUserId =
                context.User.FindFirstValue(
                    ClaimTypes.NameIdentifier);
        }

        string clientIdentifier =
            !string.IsNullOrWhiteSpace(authenticatedUserId)
                ? $"user:{authenticatedUserId}"
                : $"ip:{context.Connection.RemoteIpAddress}";

        return $"{policyName}:{clientIdentifier}";
    }

    private static async ValueTask HandleRejectedAsync(
        OnRejectedContext context,
        CancellationToken cancellationToken)
    {
        HttpResponse response = context.HttpContext.Response;

        response.StatusCode =
            StatusCodes.Status429TooManyRequests;
        response.ContentType = "application/problem+json";
        response.Headers.CacheControl = "no-store";

        int retryAfterSeconds = 60;

        if (context.Lease.TryGetMetadata(
                MetadataName.RetryAfter,
                out TimeSpan retryAfter))
        {
            retryAfterSeconds = Math.Max(
                1,
                (int)Math.Ceiling(retryAfter.TotalSeconds));
        }

        response.Headers.RetryAfter =
            retryAfterSeconds.ToString(
                CultureInfo.InvariantCulture);

        var problemDetails = new ProblemDetails
        {
            Status = StatusCodes.Status429TooManyRequests,
            Title = "Demasiadas solicitudes",
            Detail =
                "La solicitud fue limitada temporalmente. " +
                "Intente nuevamente más tarde.",
            Type =
                "https://www.rfc-editor.org/rfc/rfc6585#section-4",
            Instance = context.HttpContext.Request.Path
        };

        problemDetails.Extensions["correlationId"] =
            context.HttpContext.TraceIdentifier;

        problemDetails.Extensions["retryAfterSeconds"] =
            retryAfterSeconds;

        ILogger logger = context.HttpContext.RequestServices
            .GetRequiredService<ILoggerFactory>()
            .CreateLogger("RateLimiting");

        logger.LogWarning(
            "Solicitud rechazada por Rate Limiting. " +
            "Método: {Method}; Ruta: {Path}; " +
            "CorrelationId: {CorrelationId}",
            context.HttpContext.Request.Method,
            context.HttpContext.Request.Path,
            context.HttpContext.TraceIdentifier);

        await response.WriteAsJsonAsync(
            problemDetails,
            options: null,
            contentType: "application/problem+json; charset=utf-8",
            cancellationToken: cancellationToken);
    }
}