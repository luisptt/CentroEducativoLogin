using CentroEducativo.Identity.Api.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CentroEducativo.Identity.Api.Infrastructure.Persistence.Configurations;

public sealed class AuditOutboxMessageConfiguration
    : IEntityTypeConfiguration<AuditOutboxMessage>
{
    public void Configure(EntityTypeBuilder<AuditOutboxMessage> entity)
    {
        entity.ToTable(
            "AuditoriaOutbox",
            table =>
            {
                table.HasCheckConstraint(
                    "CK_AuditoriaOutbox_BeforeJson",
                    "[BeforeJson] IS NULL OR ISJSON([BeforeJson]) = 1");

                table.HasCheckConstraint(
                    "CK_AuditoriaOutbox_AfterJson",
                    "[AfterJson] IS NULL OR ISJSON([AfterJson]) = 1");

                table.HasCheckConstraint(
                    "CK_AuditoriaOutbox_Intentos",
                    "[AttemptCount] >= 0");
            });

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
            .HasDefaultValueSql("SYSDATETIMEOFFSET()")
            .IsRequired();

        entity.Property(message => message.AttemptCount)
            .HasDefaultValue(0)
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