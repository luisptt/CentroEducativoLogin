using CentroEducativo.Audit.Worker;
using CentroEducativo.Audit.Worker.Configuration;
using CentroEducativo.Audit.Worker.Domain;
using CentroEducativo.Audit.Worker.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using MongoDB.Driver;
using CentroEducativo.Audit.Worker.Processing;


var builder = Host.CreateApplicationBuilder(args);

var sqlConnectionString =
    builder.Configuration.GetConnectionString(
        "SqlServer")
    ?? throw new InvalidOperationException(
        "No se encontró la conexión SQL Server "
        + "del Worker.");

builder.Services.AddSingleton<TimeProvider>(
    TimeProvider.System);

builder.Services
    .AddOptions<AuditWorkerOptions>()
    .Bind(
        builder.Configuration.GetSection(
            AuditWorkerOptions.SectionName))
    .Validate(
        options =>
            options.PollingIntervalSeconds
                is >= 1 and <= 60,
        "El intervalo de consulta debe estar "
        + "entre 1 y 60 segundos.")
    .Validate(
        options =>
            options.BatchSize
                is >= 1 and <= 200,
        "El tamaño del lote debe estar "
        + "entre 1 y 200.")
    .Validate(
        options =>
            options.MaximumAttempts
                is >= 1 and <= 20,
        "La cantidad máxima de intentos debe estar "
        + "entre 1 y 20.")
    .Validate(
        options =>
            options.BaseRetryDelaySeconds
                is >= 1 and <= 300,
        "El retraso inicial de reintento no es válido.")
    .Validate(
        options =>
            options.MaximumRetryDelaySeconds
                >= options.BaseRetryDelaySeconds
            && options.MaximumRetryDelaySeconds
                <= 3600,
        "El retraso máximo de reintento no es válido.")
    .ValidateOnStart();

builder.Services
    .AddOptions<MongoDbOptions>()
    .Bind(
        builder.Configuration.GetSection(
            MongoDbOptions.SectionName))
    .Validate(
        options =>
            !string.IsNullOrWhiteSpace(
                options.ConnectionString)
            && (
                options.ConnectionString.StartsWith(
                    "mongodb://",
                    StringComparison.OrdinalIgnoreCase)
                || options.ConnectionString.StartsWith(
                    "mongodb+srv://",
                    StringComparison.OrdinalIgnoreCase)
            ),
        "La conexión MongoDB no es válida.")
    .Validate(
        options =>
            !string.IsNullOrWhiteSpace(
                options.DatabaseName)
            && options.DatabaseName.Length <= 64,
        "El nombre de la base MongoDB no es válido.")
    .Validate(
        options =>
            !string.IsNullOrWhiteSpace(
                options.CollectionName)
            && options.CollectionName.Length <= 120
            && !options.CollectionName.Contains('$'),
        "El nombre de la colección MongoDB no es válido.")
    .ValidateOnStart();

builder.Services
    .AddPooledDbContextFactory<AuditOutboxDbContext>(
        options =>
        {
            options.UseSqlServer(
                sqlConnectionString,
                sqlOptions =>
                {
                    sqlOptions.EnableRetryOnFailure(
                        maxRetryCount: 3,
                        maxRetryDelay:
                            TimeSpan.FromSeconds(5),
                        errorNumbersToAdd: null);
                });
        });

builder.Services.AddSingleton<IMongoClient>(
    serviceProvider =>
    {
        var options = serviceProvider
            .GetRequiredService<
                IOptions<MongoDbOptions>>()
            .Value;

        return new MongoClient(
            options.ConnectionString);
    });

builder.Services.AddSingleton<IMongoDatabase>(
    serviceProvider =>
    {
        var options = serviceProvider
            .GetRequiredService<
                IOptions<MongoDbOptions>>()
            .Value;

        var client = serviceProvider
            .GetRequiredService<IMongoClient>();

        return client.GetDatabase(
            options.DatabaseName);
    });

builder.Services.AddSingleton<
    IMongoCollection<AuditLogDocument>>(
    serviceProvider =>
    {
        var options = serviceProvider
            .GetRequiredService<
                IOptions<MongoDbOptions>>()
            .Value;

        var database = serviceProvider
            .GetRequiredService<IMongoDatabase>();

        return database.GetCollection<
            AuditLogDocument>(
                options.CollectionName);
    });

builder.Services.AddSingleton<TimeProvider>(
    TimeProvider.System);

builder.Services.AddSingleton<
    AuditLogDocumentMapper>();

builder.Services.AddSingleton<
    IAuditOutboxProcessor,
    AuditOutboxProcessor>();

builder.Services.AddHostedService<Worker>();

var host = builder.Build();

host.Run();