using CentroEducativo.Identity.Api.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CentroEducativo.Identity.Api.Infrastructure.Persistence.Configurations;

public sealed class ApplicationUserConfiguration
    : IEntityTypeConfiguration<ApplicationUser>
{
    public void Configure(EntityTypeBuilder<ApplicationUser> entity)
    {
        entity.ToTable("Usuarios");

        entity.Property(user => user.Nombres)
            .HasMaxLength(100)
            .IsRequired();

        entity.Property(user => user.Apellidos)
            .HasMaxLength(100)
            .IsRequired();

        entity.Property(user => user.PhoneNumber)
            .HasMaxLength(30);

        entity.Property(user => user.Activo)
            .HasDefaultValue(true)
            .IsRequired();

        entity.Property(user => user.CreadoEnUtc)
            .HasDefaultValueSql("SYSDATETIMEOFFSET()")
            .IsRequired();
    }
}