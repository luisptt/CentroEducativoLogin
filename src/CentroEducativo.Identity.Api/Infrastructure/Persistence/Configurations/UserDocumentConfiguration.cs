using CentroEducativo.Identity.Api.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CentroEducativo.Identity.Api.Infrastructure.Persistence.Configurations;

public sealed class UserDocumentConfiguration
    : IEntityTypeConfiguration<UserDocument>
{
    public void Configure(EntityTypeBuilder<UserDocument> entity)
    {
        entity.ToTable(
            "DocumentosUsuario",
            table =>
            {
                table.HasCheckConstraint(
                    "CK_DocumentosUsuario_Tamano",
                    "[SizeBytes] > 0 AND [SizeBytes] <= 10485760");

                table.HasCheckConstraint(
                    "CK_DocumentosUsuario_TipoContenido",
                    "[ContentType] IN ('application/pdf', 'image/jpeg')");

                table.HasCheckConstraint(
                    "CK_DocumentosUsuario_Extension",
                    "[Extension] IN ('.pdf', '.jpg', '.jpeg')");
            });

        entity.HasKey(document => document.Id);

        entity.Property(document => document.OriginalFileName)
            .HasMaxLength(255)
            .IsRequired();

        entity.Property(document => document.StoredFileName)
            .HasMaxLength(100)
            .IsUnicode(false)
            .IsRequired();

        entity.Property(document => document.StorageKey)
            .HasMaxLength(512)
            .IsUnicode(false)
            .IsRequired();

        entity.Property(document => document.ContentType)
            .HasMaxLength(100)
            .IsUnicode(false)
            .IsRequired();

        entity.Property(document => document.Extension)
            .HasMaxLength(10)
            .IsUnicode(false)
            .IsRequired();

        entity.Property(document => document.Sha256)
            .HasMaxLength(64)
            .IsFixedLength()
            .IsUnicode(false)
            .IsRequired();

        entity.Property(document => document.CreatedAtUtc)
            .HasDefaultValueSql("SYSDATETIMEOFFSET()")
            .IsRequired();

        entity.Property(document => document.IsActive)
            .HasDefaultValue(true)
            .IsRequired();

        entity.HasIndex(document => document.StoredFileName)
            .IsUnique();
        entity.HasIndex(document => document.StorageKey)
            .IsUnique();

        entity.HasIndex(document => new
        {
            document.UserId,
            document.IsActive
        });

        entity.HasOne(document => document.User)
            .WithMany(user => user.Documents)
            .HasForeignKey(document => document.UserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
