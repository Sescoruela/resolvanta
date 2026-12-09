using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Resolvanta.Web.Ai;
using Resolvanta.Web.Identity;
using Resolvanta.Web.Incidents;
using Resolvanta.Web.Knowledge;

namespace Resolvanta.Web.Persistence;

internal sealed class ResolvantaDbContext(DbContextOptions<ResolvantaDbContext> options)
    : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>(options)
{
    public DbSet<ClientCompany> ClientCompanies => Set<ClientCompany>();
    public DbSet<Incident> Incidents => Set<Incident>();
    public DbSet<IncidentCategory> IncidentCategories => Set<IncidentCategory>();
    public DbSet<IncidentEvent> IncidentEvents => Set<IncidentEvent>();
    public DbSet<IncidentComment> IncidentComments => Set<IncidentComment>();
    public DbSet<IncidentAttachment> IncidentAttachments => Set<IncidentAttachment>();
    public DbSet<IncidentRelation> IncidentRelations => Set<IncidentRelation>();
    public DbSet<IncidentNotification> IncidentNotifications => Set<IncidentNotification>();
    public DbSet<IncidentAiProposal> IncidentAiProposals => Set<IncidentAiProposal>();
    public DbSet<AiProposalAttempt> AiProposalAttempts => Set<AiProposalAttempt>();
    public DbSet<Article> Articles => Set<Article>();
    public DbSet<ArticleRevision> ArticleRevisions => Set<ArticleRevision>();
    public DbSet<IncidentArticleLink> IncidentArticleLinks => Set<IncidentArticleLink>();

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

        var categories = modelBuilder.Entity<IncidentCategory>();
        categories.Property(item => item.Name).HasMaxLength(IncidentCategory.NameLimit);
        categories.Property(item => item.NormalizedName).HasMaxLength(IncidentCategory.NameLimit);
        categories.Property(item => item.Version).IsRowVersion();
        categories.HasIndex(item => item.NormalizedName).HasDatabaseName(IncidentCategory.NameIndex).IsUnique();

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

        incidents.HasOne<IncidentCategory>().WithMany().HasForeignKey(item => item.CategoryId)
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
        comments.Property(comment => comment.SourceData).HasColumnType("jsonb");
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

        var articles = modelBuilder.Entity<Article>();
        articles.Property(item => item.Audience).HasConversion<string>().HasMaxLength(16);
        articles.Property(item => item.DraftTitle).HasMaxLength(Article.TitleLimit);
        articles.Property(item => item.DraftBody).HasMaxLength(Article.BodyLimit);
        articles.Property(item => item.DraftAutoReply).HasMaxLength(Incident.NoteLimit);
        articles.Property(item => item.Version).IsRowVersion();
        articles.HasOne<ClientCompany>().WithMany().HasForeignKey(item => item.ClientCompanyId)
            .OnDelete(DeleteBehavior.Restrict);
        articles.ToTable(table => table.HasCheckConstraint("CK_Articles_AudienceCompany",
            "(\"Audience\" = 'Client') = (\"ClientCompanyId\" IS NOT NULL)"));

        var revisions = modelBuilder.Entity<ArticleRevision>();
        revisions.HasKey(item => new { item.ArticleId, item.Number }).HasName(ArticleManagement.RevisionKey);
        revisions.Property(item => item.Title).HasMaxLength(Article.TitleLimit);
        revisions.Property(item => item.Body).HasMaxLength(Article.BodyLimit);
        revisions.Property(item => item.AutoReply).HasMaxLength(Incident.NoteLimit);
        revisions.HasOne<Article>().WithMany().HasForeignKey(item => item.ArticleId)
            .OnDelete(DeleteBehavior.Restrict);
        revisions.HasOne<ApplicationUser>().WithMany().HasForeignKey(item => item.AuthorId)
            .OnDelete(DeleteBehavior.Restrict);

        var articleLinks = modelBuilder.Entity<IncidentArticleLink>();
        articleLinks.HasKey(item => new { item.IncidentId, item.ArticleId }).HasName(IncidentArticleLink.PairKey);
        articleLinks.HasOne<Incident>().WithMany().HasForeignKey(item => item.IncidentId)
            .OnDelete(DeleteBehavior.Restrict);
        articleLinks.HasOne<Article>().WithMany().HasForeignKey(item => item.ArticleId)
            .OnDelete(DeleteBehavior.Restrict);

        var proposals = modelBuilder.Entity<IncidentAiProposal>();
        proposals.HasKey(item => item.IncidentId).HasName(AiProposalEndpoints.ProposalKey);
        proposals.Property(item => item.Version).IsRowVersion();
        proposals.Property(item => item.Status).HasConversion<string>().HasMaxLength(16);
        proposals.Property(item => item.Impact).HasConversion<string>().HasMaxLength(16);
        proposals.Property(item => item.Urgency).HasConversion<string>().HasMaxLength(16);
        proposals.Property(item => item.Summary).HasMaxLength(600);
        proposals.Property(item => item.Draft).HasMaxLength(Incident.NoteLimit);
        proposals.Property(item => item.Sources).HasColumnType("jsonb");
        proposals.HasIndex(item => new { item.Status, item.UpdatedAt });
        proposals.HasOne<Incident>().WithOne().HasForeignKey<IncidentAiProposal>(item => item.IncidentId)
            .OnDelete(DeleteBehavior.Restrict);
        proposals.HasOne<IncidentComment>().WithMany().HasForeignKey(item => item.ReplyCommentId)
            .OnDelete(DeleteBehavior.Restrict);
        proposals.HasOne<ApplicationUser>().WithMany().HasForeignKey(item => item.ReviewedById)
            .OnDelete(DeleteBehavior.Restrict);

        proposals.HasOne<AiProposalAttempt>().WithMany().HasForeignKey(item => item.CurrentAttemptId)
            .OnDelete(DeleteBehavior.Restrict);

        var attempts = modelBuilder.Entity<AiProposalAttempt>();
        attempts.Property(item => item.Outcome).HasConversion<string>().HasMaxLength(16);
        attempts.Property(item => item.Decision).HasConversion<string>().HasMaxLength(24);
        attempts.Property(item => item.Provider).HasMaxLength(40);
        attempts.Property(item => item.Model).HasMaxLength(200);
        attempts.HasIndex(item => item.StartedAt);
        attempts.HasOne<Incident>().WithMany().HasForeignKey(item => item.IncidentId)
            .OnDelete(DeleteBehavior.Restrict);

        users.HasData(new ApplicationUser
        {
            Id = IncidentAiProposal.ServiceUserId, Name = "Asistente de Resolvanta",
            Email = "resolvanta-ia-4a0426fc@system.invalid", NormalizedEmail = "RESOLVANTA-IA-4A0426FC@SYSTEM.INVALID",
            Status = AccountStatus.Disabled, SecurityStamp = "resolvanta-noninteractive-assistant",
            ConcurrencyStamp = "resolvanta-noninteractive-assistant"
        });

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
