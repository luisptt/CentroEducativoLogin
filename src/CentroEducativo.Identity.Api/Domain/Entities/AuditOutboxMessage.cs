namespace CentroEducativo.Identity.Api.Domain.Entities;

public sealed class AuditOutboxMessage
{
    public Guid Id { get; set; }

    public string EventType { get; set; } = string.Empty;

    public string AggregateType { get; set; } = string.Empty;

    public string? AggregateId { get; set; }

    public Guid? ActorUserId { get; set; }

    public string? ActorUserName { get; set; }

    public string? ActorRole { get; set; }

    public string? BeforeJson { get; set; }

    public string? AfterJson { get; set; }

    public bool WasSuccessful { get; set; }

    public string? IpAddress { get; set; }

    public string? UserAgent { get; set; }

    public string CorrelationId { get; set; } = string.Empty;

    public DateTimeOffset OccurredAtUtc { get; set; } =
        DateTimeOffset.UtcNow;

    public DateTimeOffset? ProcessedAtUtc { get; set; }

    public DateTimeOffset? NextAttemptAtUtc { get; set; }

    public int AttemptCount { get; set; }

    public string? LastError { get; set; }
}