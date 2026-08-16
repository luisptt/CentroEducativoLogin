namespace CentroEducativo.Identity.Api.Application.Auditing;

public sealed record AuditEvent(
    string EventType,
    string AggregateType,
    string? AggregateId,
    bool WasSuccessful,
    object? Before = null,
    object? After = null,
    Guid? ActorUserId = null,
    string? ActorUserName = null,
    string? ActorRole = null);