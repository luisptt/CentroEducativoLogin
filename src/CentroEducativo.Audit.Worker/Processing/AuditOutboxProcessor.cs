using CentroEducativo.Audit.Worker.Configuration;
using CentroEducativo.Audit.Worker.Domain;
using CentroEducativo.Audit.Worker.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using MongoDB.Driver;

namespace CentroEducativo.Audit.Worker.Processing;

public sealed class AuditOutboxProcessor
    : IAuditOutboxProcessor
{
    private readonly IDbContextFactory<AuditOutboxDbContext>
        _dbContextFactory;

    private readonly IMongoCollection<AuditLogDocument>
        _auditCollection;

    private readonly AuditLogDocumentMapper _mapper;
    private readonly AuditWorkerOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<AuditOutboxProcessor> _logger;

    public AuditOutboxProcessor(
        IDbContextFactory<AuditOutboxDbContext>
            dbContextFactory,
        IMongoCollection<AuditLogDocument>
            auditCollection,
        AuditLogDocumentMapper mapper,
        IOptions<AuditWorkerOptions> options,
        TimeProvider timeProvider,
        ILogger<AuditOutboxProcessor> logger)
    {
        _dbContextFactory = dbContextFactory;
        _auditCollection = auditCollection;
        _mapper = mapper;
        _options = options.Value;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task<int> ProcessBatchAsync(
        CancellationToken cancellationToken)
    {
        DateTimeOffset queryTimeUtc =
            _timeProvider.GetUtcNow();

        IReadOnlyList<AuditOutboxRecord> records =
            await GetPendingRecordsAsync(
                queryTimeUtc,
                cancellationToken);

        int processedCount = 0;

        foreach (AuditOutboxRecord record in records)
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                DateTimeOffset importedAtUtc =
                    _timeProvider.GetUtcNow();

                AuditLogDocument document =
                    _mapper.Map(
                        record,
                        importedAtUtc);

                await StoreIfMissingAsync(
                    document,
                    cancellationToken);

                bool markedAsProcessed =
                    await MarkAsProcessedAsync(
                        record.Id,
                        _timeProvider.GetUtcNow(),
                        cancellationToken);

                if (markedAsProcessed)
                {
                    processedCount++;
                }
            }
            catch (OperationCanceledException)
                when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                await RegisterFailureAsync(
                    record,
                    exception,
                    cancellationToken);
            }
        }

        return processedCount;
    }

    private async Task<IReadOnlyList<AuditOutboxRecord>>
        GetPendingRecordsAsync(
            DateTimeOffset nowUtc,
            CancellationToken cancellationToken)
    {
        await using AuditOutboxDbContext dbContext =
            await _dbContextFactory.CreateDbContextAsync(
                cancellationToken);

        return await dbContext
            .Set<AuditOutboxRecord>()
            .AsNoTracking()
            .Where(record =>
                record.ProcessedAtUtc == null
                && record.AttemptCount
                    < _options.MaximumAttempts
                && (
                    record.NextAttemptAtUtc == null
                    || record.NextAttemptAtUtc <= nowUtc
                ))
            .OrderBy(record => record.OccurredAtUtc)
            .ThenBy(record => record.Id)
            .Take(_options.BatchSize)
            .ToListAsync(cancellationToken);
    }

    private async Task StoreIfMissingAsync(
        AuditLogDocument document,
        CancellationToken cancellationToken)
    {
        FilterDefinition<AuditLogDocument> filter =
            Builders<AuditLogDocument>
                .Filter
                .Eq(
                    storedDocument => storedDocument.Id,
                    document.Id);

        UpdateDefinitionBuilder<AuditLogDocument>
            updateBuilder =
                Builders<AuditLogDocument>.Update;

        var updates =
            new List<UpdateDefinition<AuditLogDocument>>
            {
                updateBuilder.SetOnInsert(
                    storedDocument => storedDocument.Id,
                    document.Id),

                updateBuilder.SetOnInsert(
                    storedDocument =>
                        storedDocument.EventType,
                    document.EventType),

                updateBuilder.SetOnInsert(
                    storedDocument =>
                        storedDocument.AggregateType,
                    document.AggregateType),

                updateBuilder.SetOnInsert(
                    storedDocument =>
                        storedDocument.WasSuccessful,
                    document.WasSuccessful),

                updateBuilder.SetOnInsert(
                    storedDocument =>
                        storedDocument.CorrelationId,
                    document.CorrelationId),

                updateBuilder.SetOnInsert(
                    storedDocument =>
                        storedDocument.OccurredAtUtc,
                    document.OccurredAtUtc),

                updateBuilder.SetOnInsert(
                    storedDocument =>
                        storedDocument.ImportedAtUtc,
                    document.ImportedAtUtc),

                updateBuilder.SetOnInsert(
                    storedDocument =>
                        storedDocument.Source,
                    document.Source),

                updateBuilder.SetOnInsert(
                    storedDocument =>
                        storedDocument.SchemaVersion,
                    document.SchemaVersion)
            };

        if (document.AggregateId is not null)
        {
            updates.Add(
                updateBuilder.SetOnInsert(
                    storedDocument =>
                        storedDocument.AggregateId,
                    document.AggregateId));
        }

        if (document.ActorUserId is not null)
        {
            updates.Add(
                updateBuilder.SetOnInsert(
                    storedDocument =>
                        storedDocument.ActorUserId,
                    document.ActorUserId));
        }

        if (document.ActorUserName is not null)
        {
            updates.Add(
                updateBuilder.SetOnInsert(
                    storedDocument =>
                        storedDocument.ActorUserName,
                    document.ActorUserName));
        }

        if (document.ActorRole is not null)
        {
            updates.Add(
                updateBuilder.SetOnInsert(
                    storedDocument =>
                        storedDocument.ActorRole,
                    document.ActorRole));
        }

        if (document.Before is not null)
        {
            updates.Add(
                updateBuilder.SetOnInsert(
                    storedDocument =>
                        storedDocument.Before,
                    document.Before));
        }

        if (document.After is not null)
        {
            updates.Add(
                updateBuilder.SetOnInsert(
                    storedDocument =>
                        storedDocument.After,
                    document.After));
        }

        if (document.IpAddress is not null)
        {
            updates.Add(
                updateBuilder.SetOnInsert(
                    storedDocument =>
                        storedDocument.IpAddress,
                    document.IpAddress));
        }

        if (document.UserAgent is not null)
        {
            updates.Add(
                updateBuilder.SetOnInsert(
                    storedDocument =>
                        storedDocument.UserAgent,
                    document.UserAgent));
        }

        UpdateDefinition<AuditLogDocument> update =
            updateBuilder.Combine(updates);

        await _auditCollection.UpdateOneAsync(
            filter,
            update,
            new UpdateOptions
            {
                IsUpsert = true
            },
            cancellationToken);
    }

    private async Task<bool> MarkAsProcessedAsync(
        Guid recordId,
        DateTimeOffset processedAtUtc,
        CancellationToken cancellationToken)
    {
        await using AuditOutboxDbContext dbContext =
            await _dbContextFactory.CreateDbContextAsync(
                cancellationToken);

        int affectedRows = await dbContext
            .Set<AuditOutboxRecord>()
            .Where(record =>
                record.Id == recordId
                && record.ProcessedAtUtc == null)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(
                        record =>
                            record.ProcessedAtUtc,
                        (DateTimeOffset?)processedAtUtc)
                    .SetProperty(
                        record =>
                            record.NextAttemptAtUtc,
                        (DateTimeOffset?)null)
                    .SetProperty(
                        record =>
                            record.LastError,
                        (string?)null),
                cancellationToken);

        return affectedRows > 0;
    }

    private async Task RegisterFailureAsync(
        AuditOutboxRecord record,
        Exception exception,
        CancellationToken cancellationToken)
    {
        int attemptNumber =
            checked(record.AttemptCount + 1);

        DateTimeOffset failureTimeUtc =
            _timeProvider.GetUtcNow();

        DateTimeOffset? nextAttemptAtUtc =
            CalculateNextAttempt(
                failureTimeUtc,
                attemptNumber);

        string failureType =
            GetSafeFailureType(exception);

        await using AuditOutboxDbContext dbContext =
            await _dbContextFactory.CreateDbContextAsync(
                cancellationToken);

        await dbContext
            .Set<AuditOutboxRecord>()
            .Where(currentRecord =>
                currentRecord.Id == record.Id
                && currentRecord.ProcessedAtUtc == null
                && currentRecord.AttemptCount
                    == record.AttemptCount)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(
                        currentRecord =>
                            currentRecord.AttemptCount,
                        currentRecord =>
                            currentRecord.AttemptCount + 1)
                    .SetProperty(
                        currentRecord =>
                            currentRecord.NextAttemptAtUtc,
                        nextAttemptAtUtc)
                    .SetProperty(
                        currentRecord =>
                            currentRecord.LastError,
                        failureType),
                cancellationToken);

        _logger.LogWarning(
            "No se pudo procesar el evento de auditoría "
            + "{AuditEventId}. Intento {AttemptNumber} "
            + "de {MaximumAttempts}. Tipo: {FailureType}.",
            record.Id,
            attemptNumber,
            _options.MaximumAttempts,
            failureType);
    }

    private DateTimeOffset? CalculateNextAttempt(
        DateTimeOffset failureTimeUtc,
        int attemptNumber)
    {
        if (attemptNumber >= _options.MaximumAttempts)
        {
            return null;
        }

        int exponent = Math.Min(
            attemptNumber - 1,
            30);

        double calculatedDelaySeconds =
            _options.BaseRetryDelaySeconds
            * Math.Pow(2, exponent);

        double delaySeconds = Math.Min(
            calculatedDelaySeconds,
            _options.MaximumRetryDelaySeconds);

        return failureTimeUtc.AddSeconds(delaySeconds);
    }

    private static string GetSafeFailureType(
        Exception exception)
    {
        string failureType =
            exception.GetType().Name;

        if (string.IsNullOrWhiteSpace(failureType))
        {
            return "AuditProcessingFailure";
        }

        return failureType.Length <= 2000
            ? failureType
            : failureType[..2000];
    }
}