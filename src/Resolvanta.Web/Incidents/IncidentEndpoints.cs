using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Resolvanta.Web.Ai;
using Resolvanta.Web.Identity;
using Resolvanta.Web.Knowledge;
using Resolvanta.Web.Persistence;

namespace Resolvanta.Web.Incidents;

internal static class IncidentEndpoints
{
    public static void MapIncidentEndpoints(this WebApplication app)
    {
        var incidents = app.MapGroup("/api/incidencias")
            .RequireAuthorization()
            .AddEndpointFilter(IdentityModule.ValidateCsrfAsync);
        incidents.MapPost("", CreateAsync);
        incidents.MapGet("", ListAsync);
        incidents.MapGet("/{id:guid}", GetAsync);
        incidents.MapGet("/tecnicos", TechniciansAsync)
            .RequireAuthorization(policy => policy.RequireRole(AccountRoles.Administrator));
        incidents.MapChanges();
        incidents.MapConversation();
        incidents.MapAttachments();
        incidents.MapRelations();
        incidents.MapNotifications();
        incidents.MapSummary();
        incidents.MapIncidentArticles();
        incidents.MapIncidentAi();
        incidents.MapIncidentCategories();
    }

    private static async Task<IResult> CreateAsync(CreateRequest request, HttpContext http, ClaimsPrincipal principal,
        UserManager<ApplicationUser> users, ResolvantaDbContext db, TimeProvider clock, AiOptions ai, CancellationToken cancellationToken)
    {
        http.Response.Headers.CacheControl = "no-store";
        var user = await users.GetUserAsync(principal);
        if (user is null)
            return Results.Unauthorized();

        var access = IncidentAccess.Resolve(principal, user);
        if (!access.CanOpen ||
            (!access.Technician && request.RequesterId is Guid requestedBy && requestedBy != user.Id))
            return Results.Forbid();

        var title = request.Title?.Trim();
        var description = request.Description?.Trim();
        if (title is not { Length: > 0 and <= Incident.TitleLimit } ||
            description is not { Length: > 0 and <= Incident.DescriptionLimit })
            return Results.BadRequest();

        var requester = user;
        if (request.RequesterId is Guid requesterId && requesterId != user.Id)
        {
            var requestedUser = await users.FindByIdAsync(requesterId.ToString());
            if (requestedUser is null || !await IdentityModule.CanSignInAsync(requestedUser, db))
                return Results.NotFound();
            requester = requestedUser;
        }

        var category = request.CategoryId is Guid categoryId
            ? await db.IncidentCategories.AsNoTracking().SingleOrDefaultAsync(item => item.Id == categoryId &&
                item.IsActive, cancellationToken) : null;
        if (request.CategoryId.HasValue && category is null)
            return Results.BadRequest();

        var incident = new Incident
        {
            Title = title,
            Description = description,
            ClientCompanyId = requester.ClientCompanyId,
            CreatedById = user.Id,
            RequesterId = requester.Id,
            CategoryId = category?.Id,
            CreatedAt = clock.GetUtcNow()
        };
        db.Incidents.Add(incident);
        if (ai.AutoReplyEnabled && ai.CanUseOpenAi)
            db.IncidentAiProposals.Add(IncidentAiProposal.Queue(incident.Id, true, incident.CreatedAt));
        db.IncidentEvents.Add(IncidentEvent.Capture(incident.Id, user.Id, incident.CreatedAt,
            IncidentEventKind.Created, null, new { incident.Status }, isPublic: true));
        await db.SaveChangesAsync(cancellationToken);

        var detail = new IncidentView(incident.Id, incident.Number, incident.Status, incident.ClientCompanyId, null,
            incident.AssigneeId, null, incident.Version, incident.Title, incident.Description, incident.CreatedById,
            incident.RequesterId, incident.CreatedAt, incident.Impact, incident.Urgency, incident.CalculatedPriority,
            incident.Priority, incident.Solution, incident.PendingInformation, category?.Id, category?.Name);
        return Results.Created($"/api/incidencias/{incident.Id:D}", detail);
    }

    private static async Task<IResult> ListAsync(int? limit, long? before, string? q, IncidentStatus? status,
        IncidentPriority? priority, string? assignment, HttpContext http, ClaimsPrincipal principal,
        UserManager<ApplicationUser> users, ResolvantaDbContext db, CancellationToken cancellationToken)
    {
        http.Response.Headers.CacheControl = "no-store";
        var term = q?.Trim();
        if (limit is <= 0 or > 100 || before is <= 0 || term is { Length: > Incident.TitleLimit } ||
            (status is IncidentStatus requestedStatus && !Enum.IsDefined(requestedStatus)) ||
            (priority is IncidentPriority requestedPriority && !Enum.IsDefined(requestedPriority)) ||
            assignment is not (null or "mine" or "assigned" or "unassigned"))
            return Results.BadRequest();

        var user = await users.GetUserAsync(principal);
        if (user is null)
            return Results.Unauthorized();

        var pageSize = limit ?? 20;
        var access = IncidentAccess.Resolve(principal, user);
        var source = db.Incidents.AsNoTracking();
        var content = access.WithContent(source);
        var candidates = access.Administrator ? source : content;
        if (before is long cursor)
            candidates = candidates.Where(incident => incident.Number < cursor);
        if (status is IncidentStatus state)
            candidates = candidates.Where(incident => incident.Status == state);
        if (priority is IncidentPriority level)
        {
            var matches = content.Where(incident => incident.Priority == level).Select(incident => incident.Id);
            candidates = candidates.Where(incident => matches.Contains(incident.Id));
        }
        if (term is { Length: > 0 })
        {
            var code = term.StartsWith("SUP-", StringComparison.OrdinalIgnoreCase) ? term[4..] : term;
            var number = long.TryParse(code, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed)
                ? (long?)parsed : null;
            var pattern = "%" + term.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
            var titles = content.Where(incident => EF.Functions.ILike(incident.Title, pattern, "\\"))
                .Select(incident => incident.Id);
            candidates = candidates.Where(incident => incident.Number == number || titles.Contains(incident.Id));
        }
        var userId = access.UserId;
        candidates = assignment switch
        {
            "mine" => candidates.Where(incident => incident.AssigneeId == userId),
            "assigned" => candidates.Where(incident => incident.AssigneeId != null),
            "unassigned" => candidates.Where(incident => incident.AssigneeId == null),
            _ => candidates
        };

        var rows = await Project(candidates.OrderByDescending(incident => incident.Number), db, access,
                includeDescription: false)
            .Take(pageSize + 1).ToListAsync(cancellationToken);
        var more = rows.Count > pageSize;
        if (more)
            rows.RemoveAt(pageSize);
        return Results.Ok(new { items = rows, nextBefore = more ? rows[^1].Number : (long?)null });
    }

    private static async Task<IResult> GetAsync(Guid id, HttpContext http, ClaimsPrincipal principal,
        UserManager<ApplicationUser> users, ResolvantaDbContext db, CancellationToken cancellationToken)
    {
        http.Response.Headers.CacheControl = "no-store";
        var user = await users.GetUserAsync(principal);
        if (user is null)
            return Results.Unauthorized();

        var access = IncidentAccess.Resolve(principal, user);
        var source = db.Incidents.AsNoTracking().Where(incident => incident.Id == id);
        var visible = access.Administrator ? source : access.WithContent(source);
        var incident = await Project(visible, db, access, includeDescription: true)
            .SingleOrDefaultAsync(cancellationToken);
        return incident is null ? Results.NotFound() : Results.Ok(incident);
    }

    private static async Task<IResult> TechniciansAsync(HttpContext http, ResolvantaDbContext db,
        CancellationToken cancellationToken)
    {
        http.Response.Headers.CacheControl = "no-store";
        var query = from user in db.Users.AsNoTracking()
                    join membership in db.UserRoles on user.Id equals membership.UserId
                    join role in db.Roles on membership.RoleId equals role.Id
                    where role.Name == AccountRoles.Technician && user.Status == AccountStatus.Active &&
                        user.ClientCompanyId == null && user.EmailConfirmed
                    orderby user.Name, user.Id
                    select new { user.Id, user.Name };
        return Results.Ok(await query.ToListAsync(cancellationToken));
    }

    private static IQueryable<IncidentView> Project(IQueryable<Incident> visible, ResolvantaDbContext db,
        IncidentAccess access, bool includeDescription)
    {
        var canReadInstallation = access.Technician;
        var showClientCompany = access.Technician || access.Administrator;
        var customer = access.Customer;
        var employee = access.Employee;
        var userId = access.UserId;

        return from incident in visible
               let ownInternal = employee && incident.ClientCompanyId == null && incident.RequesterId == userId
               let showContent = canReadInstallation || customer || ownInternal
               select new IncidentView(incident.Id, incident.Number, incident.Status, incident.ClientCompanyId,
                   showClientCompany ? db.ClientCompanies.Where(company => company.Id == incident.ClientCompanyId)
                       .Select(company => company.Name).FirstOrDefault() : null,
                   incident.AssigneeId,
                   db.Users.Where(account => account.Id == incident.AssigneeId).Select(account => account.Name).FirstOrDefault(),
                   incident.Version,
                   showContent ? incident.Title : null,
                   showContent && includeDescription ? incident.Description : null,
                   showContent ? incident.CreatedById : null,
                   showContent ? incident.RequesterId : null,
                   showContent ? incident.CreatedAt : null,
                   showContent ? incident.Impact : null,
                   showContent ? incident.Urgency : null,
                   showContent ? incident.CalculatedPriority : null,
                   showContent ? incident.Priority : null,
                   showContent && includeDescription ? incident.Solution : null,
                   showContent && includeDescription ? incident.PendingInformation : null,
                   showContent ? incident.CategoryId : null,
                   showContent ? db.IncidentCategories.Where(category => category.Id == incident.CategoryId)
                       .Select(category => category.Name).FirstOrDefault() : null);
    }

    internal sealed record CreateRequest(string? Title, string? Description, Guid? RequesterId, Guid? CategoryId);
}
