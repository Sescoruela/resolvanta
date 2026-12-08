using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Resolvanta.Web.Identity;
using Resolvanta.Web.Incidents;

namespace Resolvanta.Web.Persistence;

internal sealed class ResolvantaDbContext(DbContextOptions<ResolvantaDbContext> options)
    : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>(options)
{
    public DbSet<ClientCompany> ClientCompanies => Set<ClientCompany>();
    public DbSet<Incident> Incidents => Set<Incident>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.HasDefaultSchema("resolvanta");

        modelBuilder.Entity<ClientCompany>().Property(company => company.Name).HasMaxLength(200);
        var users = modelBuilder.Entity<ApplicationUser>();
        users.Property(user => user.Name).HasMaxLength(200);
        users.Property(user => user.Email).IsRequired();
        users.Property(user => user.Status).HasConversion<string>().HasMaxLength(24);
        users.HasIndex(user => user.NormalizedEmail).IsUnique();
        users.HasOne(user => user.ClientCompany).WithMany().HasForeignKey(user => user.ClientCompanyId)
            .OnDelete(DeleteBehavior.Restrict);
        users.HasOne<ApplicationUser>().WithMany().HasForeignKey(user => user.InvitedById)
            .OnDelete(DeleteBehavior.Restrict);

        var incidents = modelBuilder.Entity<Incident>();
        incidents.Property(incident => incident.Number).UseIdentityAlwaysColumn();
        incidents.HasIndex(incident => incident.Number).IsUnique();
        incidents.Property(incident => incident.Title).HasMaxLength(160);
        incidents.Property(incident => incident.Description).HasMaxLength(8000);
        incidents.Property(incident => incident.Status).HasConversion<string>().HasMaxLength(32);
        incidents.HasIndex(incident => new { incident.ClientCompanyId, incident.Number });
        incidents.HasIndex(incident => new { incident.RequesterId, incident.Number });
        incidents.HasOne<ClientCompany>().WithMany().HasForeignKey(incident => incident.ClientCompanyId)
            .OnDelete(DeleteBehavior.Restrict);
        incidents.HasOne<ApplicationUser>().WithMany().HasForeignKey(incident => incident.CreatedById)
            .OnDelete(DeleteBehavior.Restrict);
        incidents.HasOne<ApplicationUser>().WithMany().HasForeignKey(incident => incident.RequesterId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<IdentityRole<Guid>>().HasData(
            AccountRoles.All.Select((name, index) => new IdentityRole<Guid>
            {
                Id = new Guid(index + 1, 0, 0, new byte[8]),
                Name = name,
                NormalizedName = name.ToUpperInvariant(),
                ConcurrencyStamp = name
            }));
    }
}
