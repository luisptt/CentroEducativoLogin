using CentroEducativo.Identity.Api.Domain.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace CentroEducativo.Identity.Api.Infrastructure.Persistence;

public sealed class ApplicationDbContext
    : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>
{
    public ApplicationDbContext(
        DbContextOptions<ApplicationDbContext> options)
        : base(options)
    {
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<ApplicationUser>(entity =>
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
                .HasDefaultValue(true);

            entity.Property(user => user.CreadoEnUtc)
                .IsRequired();
        });

        builder.Entity<IdentityRole<Guid>>()
            .ToTable("Roles");

        builder.Entity<IdentityUserRole<Guid>>()
            .ToTable("UsuarioRoles");

        builder.Entity<IdentityUserClaim<Guid>>()
            .ToTable("UsuarioClaims");

        builder.Entity<IdentityUserLogin<Guid>>()
            .ToTable("UsuarioLogins");

        builder.Entity<IdentityRoleClaim<Guid>>()
            .ToTable("RolClaims");

        builder.Entity<IdentityUserToken<Guid>>()
            .ToTable("UsuarioTokens");
    }
}