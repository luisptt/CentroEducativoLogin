using CentroEducativo.Audit.Worker.Domain;
using Microsoft.EntityFrameworkCore;

namespace CentroEducativo.Audit.Worker.Persistence;

public sealed class AuditOutboxDbContext : DbContext
{
    public AuditOutboxDbContext(
        DbContextOptions<AuditOutboxDbContext> options)
        : base(options)
    {
    }

    public DbSet<AuditOutboxRecord> Messages =>
        Set<AuditOutboxRecord>();

    protected override void OnModelCreating(
        ModelBuilder modelBuilder)
    {
        var entity =
            modelBuilder.Entity<AuditOutboxRecord>();

        entity.ToTable(
            "AuditoriaOutbox",
            "dbo");

        entity.HasKey(message => message.Id);

        entity.Property(message => message.EventType)
            .HasMaxLength(150)
            .IsRequired();

        entity.Property(message => message.AggregateType)
            .HasMaxLength(100)
            .IsRequired();

        entity.Property(message => message.AggregateId)
            .HasMaxLength(100);

        entity.Property(message => message.ActorUserName)
            .HasMaxLength(256);

        entity.Property(message => message.ActorRole)
            .HasMaxLength(100);

        entity.Property(message => message.BeforeJson)
            .HasColumnType("nvarchar(max)");

        entity.Property(message => message.AfterJson)
            .HasColumnType("nvarchar(max)");

        entity.Property(message => message.IpAddress)
            .HasMaxLength(64)
            .IsUnicode(false);

        entity.Property(message => message.UserAgent)
            .HasMaxLength(512);

        entity.Property(message => message.CorrelationId)
            .HasMaxLength(100)
            .IsUnicode(false)
            .IsRequired();

        entity.Property(message => message.OccurredAtUtc)
            .IsRequired();

        entity.Property(message => message.AttemptCount)
            .IsRequired();

        entity.Property(message => message.LastError)
            .HasMaxLength(2000);

        entity.HasIndex(message => new
        {
            message.ProcessedAtUtc,
            message.NextAttemptAtUtc,
            message.OccurredAtUtc
        });

        entity.HasIndex(message => message.CorrelationId);

        entity.HasIndex(message => message.ActorUserId);
    }
}