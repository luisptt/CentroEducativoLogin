using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace CentroEducativo.Audit.Worker.Domain;

public sealed class AuditLogDocument
{
    [BsonId]
    public string Id { get; set; } = string.Empty;

    [BsonElement("eventType")]
    public string EventType { get; set; } =
        string.Empty;

    [BsonElement("aggregateType")]
    public string AggregateType { get; set; } =
        string.Empty;

    [BsonElement("aggregateId")]
    [BsonIgnoreIfNull]
    public string? AggregateId { get; set; }

    [BsonElement("actorUserId")]
    [BsonIgnoreIfNull]
    public string? ActorUserId { get; set; }

    [BsonElement("actorUserName")]
    [BsonIgnoreIfNull]
    public string? ActorUserName { get; set; }

    [BsonElement("actorRole")]
    [BsonIgnoreIfNull]
    public string? ActorRole { get; set; }

    [BsonElement("before")]
    [BsonIgnoreIfNull]
    public BsonValue? Before { get; set; }

    [BsonElement("after")]
    [BsonIgnoreIfNull]
    public BsonValue? After { get; set; }

    [BsonElement("wasSuccessful")]
    public bool WasSuccessful { get; set; }

    [BsonElement("ipAddress")]
    [BsonIgnoreIfNull]
    public string? IpAddress { get; set; }

    [BsonElement("userAgent")]
    [BsonIgnoreIfNull]
    public string? UserAgent { get; set; }

    [BsonElement("correlationId")]
    public string CorrelationId { get; set; } =
        string.Empty;

    [BsonElement("occurredAtUtc")]
    [BsonDateTimeOptions(Kind = DateTimeKind.Utc)]
    public DateTime OccurredAtUtc { get; set; }

    [BsonElement("importedAtUtc")]
    [BsonDateTimeOptions(Kind = DateTimeKind.Utc)]
    public DateTime ImportedAtUtc { get; set; }

    [BsonElement("source")]
    public string Source { get; set; } =
        "sqlserver-outbox";

    [BsonElement("schemaVersion")]
    public int SchemaVersion { get; set; } = 1;
}