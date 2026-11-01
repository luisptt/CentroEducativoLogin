using System.Diagnostics;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization;
using CentroEducativo.Identity.Api.Application.Abstractions.Auditing;
using CentroEducativo.Identity.Api.Application.Auditing;
using CentroEducativo.Identity.Api.Domain.Entities;
using CentroEducativo.Identity.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;

namespace CentroEducativo.Identity.Api.Infrastructure.Auditing;

public sealed class AuditOutboxService
    : IAuditOutboxService
{
    private const int MaximumSnapshotLength = 65536;

    private static readonly JsonSerializerOptions JsonOptions =
        new(JsonSerializerDefaults.Web)
        {
            DefaultIgnoreCondition =
                JsonIgnoreCondition.WhenWritingNull
        };

    private readonly ApplicationDbContext _dbContext;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly TimeProvider _timeProvider;

    public AuditOutboxService(
        ApplicationDbContext dbContext,
        IHttpContextAccessor httpContextAccessor,
        TimeProvider timeProvider)
    {
        _dbContext = dbContext;
        _httpContextAccessor = httpContextAccessor;
        _timeProvider = timeProvider;
    }

    public void Enqueue(AuditEvent auditEvent)
    {
        ArgumentNullException.ThrowIfNull(auditEvent);

        HttpContext? httpContext =
            _httpContextAccessor.HttpContext;

        var message = new AuditOutboxMessage
        {
            Id = Guid.NewGuid(),

            EventType = ValidateRequired(
                auditEvent.EventType,
                150,
                nameof(auditEvent.EventType)),

            AggregateType = ValidateRequired(
                auditEvent.AggregateType,
                100,
                nameof(auditEvent.AggregateType)),

            AggregateId = ValidateOptional(
                auditEvent.AggregateId,
                100,
                nameof(auditEvent.AggregateId)),

            ActorUserId = ResolveActorUserId(
                auditEvent,
                httpContext),

            ActorUserName = TruncateOptional(
                auditEvent.ActorUserName ??
                httpContext?.User.Identity?.Name,
                256),

            ActorRole = TruncateOptional(
                auditEvent.ActorRole
                ?? httpContext?.User.FindFirstValue("role")
                ?? httpContext?.User.FindFirstValue(ClaimTypes.Role),
                100),

            BeforeJson = SerializeSnapshot(
                auditEvent.Before),

            AfterJson = SerializeSnapshot(
                auditEvent.After),

            WasSuccessful = auditEvent.WasSuccessful,

            IpAddress = TruncateOptional(
                httpContext?
                    .Connection
                    .RemoteIpAddress?
                    .ToString(),
                64),

            UserAgent = TruncateOptional(
                httpContext?
                    .Request
                    .Headers
                    .UserAgent
                    .ToString(),
                512),

            CorrelationId = ResolveCorrelationId(
                httpContext),

            OccurredAtUtc =
                _timeProvider.GetUtcNow(),

            AttemptCount = 0,
            ProcessedAtUtc = null,
            NextAttemptAtUtc = null,
            LastError = null
        };

        _dbContext.AuditOutboxMessages.Add(message);
    }

    private static Guid? ResolveActorUserId(
        AuditEvent auditEvent,
        HttpContext? httpContext)
    {
        if (auditEvent.ActorUserId.HasValue)
        {
            return auditEvent.ActorUserId;
        }

        if (httpContext?
                .User
                .Identity?
                .IsAuthenticated != true)
        {
            return null;
        }

        string? userId = httpContext.User.FindFirstValue(
            ClaimTypes.NameIdentifier);

        return Guid.TryParse(userId, out Guid parsedUserId)
            ? parsedUserId
            : null;
    }

    private static string ResolveCorrelationId(
        HttpContext? httpContext)
    {
        string? correlationId =
            httpContext?.TraceIdentifier;

        if (!string.IsNullOrWhiteSpace(correlationId) &&
            correlationId.Length <= 100)
        {
            return correlationId;
        }

        return ActivityTraceId
            .CreateRandom()
            .ToString();
    }

    private static string? SerializeSnapshot(
        object? snapshot)
    {
        if (snapshot is null)
        {
            return null;
        }

        string json = JsonSerializer.Serialize(
            snapshot,
            snapshot.GetType(),
            JsonOptions);

        if (json.Length > MaximumSnapshotLength)
        {
            throw new InvalidOperationException(
                "La instantánea de auditoría excede el límite permitido.");
        }

        using JsonDocument document =
            JsonDocument.Parse(json);

        if (document.RootElement.ValueKind is not
            JsonValueKind.Object and not
            JsonValueKind.Array)
        {
            throw new InvalidOperationException(
                "La instantánea debe ser un objeto o arreglo JSON.");
        }

        EnsureNoSensitiveFields(
            document.RootElement);

        return json;
    }

    private static void EnsureNoSensitiveFields(
        JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (
                JsonProperty property
                in element.EnumerateObject())
            {
                if (IsSensitiveProperty(
                        property.Name))
                {
                    throw new InvalidOperationException(
                        "La auditoría contiene un campo sensible.");
                }

                EnsureNoSensitiveFields(
                    property.Value);
            }

            return;
        }

        if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (
                JsonElement item
                in element.EnumerateArray())
            {
                EnsureNoSensitiveFields(item);
            }
        }
    }

    private static bool IsSensitiveProperty(
        string propertyName)
    {
        return propertyName.Contains(
                   "password",
                   StringComparison.OrdinalIgnoreCase) ||
               propertyName.Contains(
                   "contraseña",
                   StringComparison.OrdinalIgnoreCase) ||
               propertyName.Contains(
                   "contrasena",
                   StringComparison.OrdinalIgnoreCase) ||
               propertyName.Contains(
                   "token",
                   StringComparison.OrdinalIgnoreCase) ||
               propertyName.Contains(
                   "secret",
                   StringComparison.OrdinalIgnoreCase) ||
               propertyName.Contains(
                   "pepper",
                   StringComparison.OrdinalIgnoreCase) ||
               propertyName.Contains(
                   "salt",
                   StringComparison.OrdinalIgnoreCase) ||
               propertyName.Equals(
                   "securityStamp",
                   StringComparison.OrdinalIgnoreCase) ||
               propertyName.Equals(
                   "authenticatorKey",
                   StringComparison.OrdinalIgnoreCase);
    }

    private static string ValidateRequired(
        string value,
        int maximumLength,
        string fieldName)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException(
                "El valor es obligatorio.",
                fieldName);
        }

        string normalized = value.Trim();

        if (normalized.Length > maximumLength)
        {
            throw new ArgumentException(
                "El valor excede la longitud permitida.",
                fieldName);
        }

        return normalized;
    }

    private static string? ValidateOptional(
        string? value,
        int maximumLength,
        string fieldName)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        string normalized = value.Trim();

        if (normalized.Length > maximumLength)
        {
            throw new ArgumentException(
                "El valor excede la longitud permitida.",
                fieldName);
        }

        return normalized;
    }

    private static string? TruncateOptional(
        string? value,
        int maximumLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        string normalized = value.Trim();

        return normalized.Length <= maximumLength
            ? normalized
            : normalized[..maximumLength];
    }
}