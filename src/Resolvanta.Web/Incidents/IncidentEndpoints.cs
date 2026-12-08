using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Resolvanta.Web.Identity;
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
        incidents.MapChanges();
        incidents.MapConversation();
    }

    private static async Task<IResult> CreateAsync(CreateRequest request, HttpContext http, ClaimsPrincipal principal,
        UserManager<ApplicationUser> users, ResolvantaDbContext db, TimeProvider clock, CancellationToken cancellationToken)
    {
        http.Response.Headers.CacheControl = "no-store";
        var user = await users.GetUserAsync(principal);
        if (user is null)
            return Results.Unauthorized();

        var access = IncidentAccess.Resolve(principal, user);
        if (!(access.Customer || access.Employee || access.Technician) ||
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

        var incident = new Incident
        {
            Title = title,
            Description = description,
            ClientCompanyId = requester.ClientCompanyId,
            CreatedById = user.Id,
            RequesterId = requester.Id,
            CreatedAt = clock.GetUtcNow()
        };
        db.Incidents.Add(incident);
        db.IncidentEvents.Add(IncidentEvent.Capture(incident.Id, user.Id, incident.CreatedAt,
            IncidentEventKind.Created, null, new { incident.Status }, isPublic: true));
        await db.SaveChangesAsync(cancellationToken);

        var detail = new IncidentView(incident.Id, incident.Number, incident.Status, incident.ClientCompanyId,
            incident.AssigneeId, incident.Version, incident.Title, incident.Description, incident.CreatedById,
            incident.RequesterId, incident.CreatedAt, incident.Impact, incident.Urgency, incident.CalculatedPriority,
            incident.Priority, incident.Solution, incident.PendingInformation);
        return Results.Created($"/api/incidencias/{incident.Id:D}", detail);
    }

    private static async Task<IResult> ListAsync(int? limit, long? before, HttpContext http, ClaimsPrincipal principal,
        UserManager<ApplicationUser> users, ResolvantaDbContext db, CancellationToken cancellationToken)
    {
        http.Response.Headers.CacheControl = "no-store";
        if (limit is <= 0 or > 100 || before is <= 0)
            return Results.BadRequest();

        var user = await users.GetUserAsync(principal);
        if (user is null)
            return Results.Unauthorized();

        var pageSize = limit ?? 20;
        var candidates = db.Incidents.AsNoTracking();
        if (before is long cursor)
            candidates = candidates.Where(incident => incident.Number < cursor);

        var rows = await VisibleIncidents(candidates.OrderByDescending(incident => incident.Number),
                principal, user, includeDescription: false)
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

        var candidates = db.Incidents.AsNoTracking().Where(incident => incident.Id == id);
        var incident = await VisibleIncidents(candidates, principal, user, includeDescription: true)
            .SingleOrDefaultAsync(cancellationToken);
        return incident is null ? Results.NotFound() : Results.Ok(incident);
    }

    private static IQueryable<IncidentView> VisibleIncidents(IQueryable<Incident> candidates, ClaimsPrincipal principal,
        ApplicationUser user, bool includeDescription)
    {
        var access = IncidentAccess.Resolve(principal, user);
        var visible = access.Administrator ? candidates : access.WithContent(candidates);
        var canReadInstallation = access.Technician;
        var customer = access.Customer;
        var employee = access.Employee;
        var userId = access.UserId;

        return from incident in visible
               let ownInternal = employee && incident.ClientCompanyId == null && incident.RequesterId == userId
               let showContent = canReadInstallation || customer || ownInternal
               select new IncidentView(incident.Id, incident.Number, incident.Status, incident.ClientCompanyId,
                   incident.AssigneeId, incident.Version,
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
                   showContent && includeDescription ? incident.PendingInformation : null);
    }

    internal sealed record CreateRequest(string? Title, string? Description, Guid? RequesterId);
}
