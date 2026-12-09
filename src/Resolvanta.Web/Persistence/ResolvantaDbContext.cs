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
    public DbSet<IncidentEvent> IncidentEvents => Set<IncidentEvent>();
    public DbSet<IncidentComment> IncidentComments => Set<IncidentComment>();
    public DbSet<IncidentAttachment> IncidentAttachments => Set<IncidentAttachment>();
    public DbSet<IncidentRelation> IncidentRelations => Set<IncidentRelation>();
    public DbSet<IncidentNotification> IncidentNotifications => Set<IncidentNotification>();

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
        incidents.Property(incident => incident.Title).HasMaxLength(Incident.TitleLimit);
        incidents.Property(incident => incident.Description).HasMaxLength(Incident.DescriptionLimit);
        incidents.Property(incident => incident.Status).HasConversion<string>().HasMaxLength(32);
        incidents.HasIndex(incident => new { incident.ClientCompanyId, incident.Number });
        incidents.HasIndex(incident => new { incident.RequesterId, incident.Number });
        incidents.HasOne<ClientCompany>().WithMany().HasForeignKey(incident => incident.ClientCompanyId)
            .OnDelete(DeleteBehavior.Restrict);
        incidents.HasOne<ApplicationUser>().WithMany().HasForeignKey(incident => incident.CreatedById)
            .OnDelete(DeleteBehavior.Restrict);
        incidents.HasOne<ApplicationUser>().WithMany().HasForeignKey(incident => incident.RequesterId)
            .OnDelete(DeleteBehavior.Restrict);

        incidents.Property(incident => incident.Version).IsRowVersion();
        incidents.Property(incident => incident.Impact).HasConversion<string>().HasMaxLength(16);
        incidents.Property(incident => incident.Urgency).HasConversion<string>().HasMaxLength(16);
        incidents.Property(incident => incident.CalculatedPriority).HasConversion<string>().HasMaxLength(16);
        incidents.Property(incident => incident.Priority).HasConversion<string>().HasMaxLength(16);
        incidents.Property(incident => incident.Solution).HasMaxLength(Incident.NoteLimit);
        incidents.Property(incident => incident.PendingInformation).HasMaxLength(Incident.NoteLimit);
        incidents.HasOne<ApplicationUser>().WithMany().HasForeignKey(incident => incident.AssigneeId)
            .OnDelete(DeleteBehavior.Restrict);

        var comments = modelBuilder.Entity<IncidentComment>();
        comments.Property(comment => comment.Body).HasMaxLength(Incident.NoteLimit);
        comments.Property(comment => comment.Version).IsRowVersion();
        comments.HasIndex(comment => new { comment.IncidentId, comment.CreatedAt, comment.Id });
        comments.HasOne<Incident>().WithMany().HasForeignKey(comment => comment.IncidentId)
            .OnDelete(DeleteBehavior.Restrict);
        comments.HasOne(comment => comment.Author).WithMany().HasForeignKey(comment => comment.AuthorId)
            .OnDelete(DeleteBehavior.Restrict);

        var attachments = modelBuilder.Entity<IncidentAttachment>();
        attachments.Property(item => item.Name).HasMaxLength(200);
        attachments.Property(item => item.MediaType).HasMaxLength(32);
        attachments.HasIndex(item => new { item.IncidentId, item.WithdrawnAt });
        attachments.HasOne<Incident>().WithMany().HasForeignKey(item => item.IncidentId)
            .OnDelete(DeleteBehavior.Restrict);
        attachments.HasOne(item => item.Comment).WithMany().HasForeignKey(item => item.CommentId)
            .OnDelete(DeleteBehavior.Restrict);

        var relations = modelBuilder.Entity<IncidentRelation>();
        relations.HasKey(item => new { item.FirstIncidentId, item.SecondIncidentId }).HasName(IncidentRelation.PairKey);
        relations.ToTable(table => table.HasCheckConstraint("CK_IncidentRelations_OrderedPair",
            "\"FirstIncidentId\" < \"SecondIncidentId\""));
        relations.Property(item => item.Kind).HasConversion<string>().HasMaxLength(16);
        relations.HasOne<Incident>().WithMany().HasForeignKey(item => item.FirstIncidentId)
            .OnDelete(DeleteBehavior.Restrict);
        relations.HasOne<Incident>().WithMany().HasForeignKey(item => item.SecondIncidentId)
            .OnDelete(DeleteBehavior.Restrict);

        var notifications = modelBuilder.Entity<IncidentNotification>();
        notifications.Property(item => item.Kind).HasConversion<string>().HasMaxLength(20);
        notifications.Property(item => item.Status).HasConversion<string>().HasMaxLength(32);
        notifications.HasIndex(item => new { item.RecipientId, item.CreatedAt, item.Id });
        notifications.HasIndex(item => item.RecipientId).HasFilter("\"ReadAt\" IS NULL");
        notifications.HasOne<Incident>().WithMany().HasForeignKey(item => item.IncidentId)
            .OnDelete(DeleteBehavior.Restrict);
        notifications.HasOne<ApplicationUser>().WithMany().HasForeignKey(item => item.RecipientId)
            .OnDelete(DeleteBehavior.Restrict);

        var events = modelBuilder.Entity<IncidentEvent>();
        events.Property(item => item.Kind).HasConversion<string>().HasMaxLength(32);
        events.Property(item => item.PreviousValues).HasColumnType("jsonb");
        events.Property(item => item.NewValues).HasColumnType("jsonb");
        events.Property(item => item.PublicNote).HasMaxLength(Incident.NoteLimit);
        events.Property(item => item.InternalNote).HasMaxLength(Incident.NoteLimit);
        events.HasIndex(item => new { item.IncidentId, item.CreatedAt, item.Id });
        events.HasOne<IncidentComment>().WithMany().HasForeignKey(item => item.CommentId)
            .OnDelete(DeleteBehavior.Restrict);
        events.HasOne<Incident>().WithMany().HasForeignKey(item => item.IncidentId)
            .OnDelete(DeleteBehavior.Restrict);
        events.HasOne<ApplicationUser>().WithMany().HasForeignKey(item => item.ActorId)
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
