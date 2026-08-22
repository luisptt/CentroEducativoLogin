using CentroEducativo.Audit.Worker.Domain;
using MongoDB.Bson;

namespace CentroEducativo.Audit.Worker.Processing;

public sealed class AuditLogDocumentMapper
{
    public AuditLogDocument Map(
        AuditOutboxRecord source,
        DateTimeOffset importedAtUtc)
    {
        ArgumentNullException.ThrowIfNull(source);

        if (source.Id == Guid.Empty)
        {
            throw new InvalidOperationException(
                "El evento de auditoría no tiene un identificador válido.");
        }

        if (string.IsNullOrWhiteSpace(source.EventType))
        {
            throw new InvalidOperationException(
                "El evento de auditoría no tiene un tipo válido.");
        }

        if (string.IsNullOrWhiteSpace(source.AggregateType))
        {
            throw new InvalidOperationException(
                "El evento de auditoría no tiene un agregado válido.");
        }

        if (string.IsNullOrWhiteSpace(source.CorrelationId))
        {
            throw new InvalidOperationException(
                "El evento de auditoría no tiene un identificador de correlación.");
        }

        return new AuditLogDocument
        {
            Id = source.Id.ToString("D"),
            EventType = source.EventType,
            AggregateType = source.AggregateType,
            AggregateId = source.AggregateId,

            ActorUserId =
                source.ActorUserId?.ToString("D"),

            ActorUserName = source.ActorUserName,
            ActorRole = source.ActorRole,

            Before = ParseSnapshot(
                source.BeforeJson,
                nameof(source.BeforeJson)),

            After = ParseSnapshot(
                source.AfterJson,
                nameof(source.AfterJson)),

            WasSuccessful = source.WasSuccessful,
            IpAddress = source.IpAddress,
            UserAgent = source.UserAgent,
            CorrelationId = source.CorrelationId,

            OccurredAtUtc =
                source.OccurredAtUtc.UtcDateTime,

            ImportedAtUtc =
                importedAtUtc.UtcDateTime,

            Source = "sqlserver-outbox",
            SchemaVersion = 1
        };
    }

    private static BsonValue? ParseSnapshot(
        string? json,
        string fieldName)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        BsonDocument wrapper = BsonDocument.Parse(
            "{\"value\":" + json + "}");

        BsonValue value = wrapper["value"];

        if (value.BsonType is not BsonType.Document
            and not BsonType.Array)
        {
            throw new InvalidOperationException(
                $"El campo {fieldName} no contiene "
                + "un objeto o arreglo JSON.");
        }

        return value;
    }
}