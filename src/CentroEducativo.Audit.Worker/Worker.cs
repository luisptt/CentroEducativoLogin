using CentroEducativo.Audit.Worker.Configuration;
using CentroEducativo.Audit.Worker.Processing;
using Microsoft.Extensions.Options;

namespace CentroEducativo.Audit.Worker;

public sealed class Worker : BackgroundService
{
    private readonly IAuditOutboxProcessor _processor;
    private readonly AuditWorkerOptions _options;
    private readonly ILogger<Worker> _logger;

    public Worker(
        IAuditOutboxProcessor processor,
        IOptions<AuditWorkerOptions> options,
        ILogger<Worker> logger)
    {
        _processor = processor;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(
        CancellationToken stoppingToken)
    {
        _logger.LogInformation(
            "El Worker de auditoría fue iniciado.");

        while (!stoppingToken.IsCancellationRequested)
        {
            bool delayRequired = true;

            try
            {
                int processedCount =
                    await _processor.ProcessBatchAsync(
                        stoppingToken);

                if (processedCount > 0)
                {
                    _logger.LogInformation(
                        "Se procesaron {ProcessedCount} "
                        + "eventos de auditoría.",
                        processedCount);

                    delayRequired = false;
                }
            }
            catch (OperationCanceledException)
                when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                _logger.LogError(
                    "El ciclo de auditoría no pudo completarse. "
                    + "Tipo de error: {FailureType}.",
                    exception.GetType().Name);
            }

            if (!delayRequired)
            {
                continue;
            }

            try
            {
                await Task.Delay(
                    TimeSpan.FromSeconds(
                        _options.PollingIntervalSeconds),
                    stoppingToken);
            }
            catch (OperationCanceledException)
                when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }

        _logger.LogInformation(
            "El Worker de auditoría fue detenido.");
    }
}