using CentroEducativo.Identity.Api.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CentroEducativo.Identity.Api.Infrastructure.Persistence.Configurations;

public sealed class MfaChallengeConfiguration
    : IEntityTypeConfiguration<MfaChallenge>
{
    public void Configure(
        EntityTypeBuilder<MfaChallenge> builder)
    {
        builder.ToTable(
            "DesafiosMfa",
            table =>
            {
                table.HasCheckConstraint(
                    "CK_DesafiosMfa_Proposito",
                    "[Purpose] IN (1, 2)");

                table.HasCheckConstraint(
                    "CK_DesafiosMfa_Expiracion",
                    "[ExpiresAtUtc] > [CreatedAtUtc]");

                table.HasCheckConstraint(
                    "CK_DesafiosMfa_Intentos",
                    "[FailedAttempts] >= 0");

                table.HasCheckConstraint(
                    "CK_DesafiosMfa_Consumido",
                    "[ConsumedAtUtc] IS NULL "
                    + "OR [ConsumedAtUtc] >= [CreatedAtUtc]");

                table.HasCheckConstraint(
                    "CK_DesafiosMfa_Revocado",
                    "[RevokedAtUtc] IS NULL "
                    + "OR [RevokedAtUtc] >= [CreatedAtUtc]");

                table.HasCheckConstraint(
                    "CK_DesafiosMfa_EstadoTerminal",
                    "NOT ([ConsumedAtUtc] IS NOT NULL "
                    + "AND [RevokedAtUtc] IS NOT NULL)");
            });

        builder.HasKey(challenge => challenge.Id);

        builder.Property(challenge => challenge.Id)
            .ValueGeneratedNever();

        builder.Property(challenge => challenge.TokenHash)
            .HasMaxLength(64)
            .IsUnicode(false)
            .IsFixedLength()
            .IsRequired();

        builder.Property(challenge => challenge.Purpose)
            .HasConversion<byte>()
            .HasColumnType("tinyint")
            .IsRequired();

        builder.Property(challenge => challenge.CreatedAtUtc)
            .IsRequired();

        builder.Property(challenge => challenge.ExpiresAtUtc)
            .IsRequired();

        builder.Property(challenge => challenge.FailedAttempts)
            .HasDefaultValue(0)
            .IsRequired();

        builder.Property(challenge => challenge.RowVersion)
            .IsRowVersion()
            .IsConcurrencyToken();

        builder.HasIndex(challenge => challenge.TokenHash)
            .IsUnique()
            .HasDatabaseName(
                "UX_DesafiosMfa_TokenHash");

        builder.HasIndex(challenge => challenge.UserId)
            .IsUnique()
            .HasFilter(
                "[ConsumedAtUtc] IS NULL "
                + "AND [RevokedAtUtc] IS NULL")
            .HasDatabaseName(
                "UX_DesafiosMfa_Usuario_Activo");

        builder.HasIndex(challenge => challenge.ExpiresAtUtc)
            .HasDatabaseName(
                "IX_DesafiosMfa_Expiracion");

        builder.HasOne(challenge => challenge.User)
            .WithMany(user => user.MfaChallenges)
            .HasForeignKey(challenge => challenge.UserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}