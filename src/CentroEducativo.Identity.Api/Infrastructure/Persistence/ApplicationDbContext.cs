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

    public DbSet<UserDocument> UserDocuments =>
        Set<UserDocument>();

    public DbSet<RefreshToken> RefreshTokens =>
        Set<RefreshToken>();

    public DbSet<MfaChallenge> MfaChallenges =>
    Set<MfaChallenge>();

    public DbSet<AuditOutboxMessage> AuditOutboxMessages =>
        Set<AuditOutboxMessage>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.ApplyConfigurationsFromAssembly(
            typeof(ApplicationDbContext).Assembly);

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