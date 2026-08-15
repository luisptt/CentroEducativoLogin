using CentroEducativo.Identity.Api.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CentroEducativo.Identity.Api.Infrastructure.Persistence.Configurations;

public sealed class RefreshTokenConfiguration
    : IEntityTypeConfiguration<RefreshToken>
{
    public void Configure(EntityTypeBuilder<RefreshToken> entity)
    {
        entity.ToTable(
            "TokensRenovacion",
            table =>
            {
                table.HasCheckConstraint(
                    "CK_TokensRenovacion_Expiracion",
                    "[ExpiresAtUtc] > [CreatedAtUtc]");
            });

        entity.HasKey(token => token.Id);

        entity.Property(token => token.TokenHash)
            .HasMaxLength(64)
            .IsFixedLength()
            .IsUnicode(false)
            .IsRequired();

        entity.Property(token => token.CreatedAtUtc)
            .HasDefaultValueSql("SYSDATETIMEOFFSET()")
            .IsRequired();

        entity.Property(token => token.ExpiresAtUtc)
            .IsRequired();

        entity.Property(token => token.RevocationReason)
            .HasMaxLength(500);

        entity.Property(token => token.RowVersion)
            .IsRowVersion();

        entity.HasIndex(token => token.TokenHash)
            .IsUnique();

        entity.HasIndex(token => new
        {
            token.UserId,
            token.ExpiresAtUtc
        });

        entity.HasIndex(token => token.ReplacedByTokenId);

        entity.HasOne(token => token.User)
            .WithMany(user => user.RefreshTokens)
            .HasForeignKey(token => token.UserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}