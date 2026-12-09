using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Resolvanta.Web.Identity;
using Resolvanta.Web.Persistence;

namespace Resolvanta.Web.Incidents;

internal static class IncidentNotifications
{
    public static void MapNotifications(this RouteGroupBuilder group)
    {
        var notifications = group.MapGroup("/notificaciones");
        notifications.MapGet("", ListAsync);
        notifications.MapGet("/no-leidas", UnreadAsync);
        notifications.MapPost("/{notificationId:guid}/leer", ReadAsync);
    }

    public static void Enqueue(ResolvantaDbContext db, IncidentEvent entry, Guid? recipientId,
        IncidentNotificationKind kind, IncidentStatus? status = null)
    {
        if (recipientId is not Guid recipient || recipient == entry.ActorId)
            return;

        db.IncidentNotifications.Add(new IncidentNotification
        {
            IncidentId = entry.IncidentId, RecipientId = recipient, Kind = kind, Status = status,
            CreatedAt = entry.CreatedAt
        });
    }

    private static async Task<IResult> ListAsync(Guid? before, HttpContext http, ClaimsPrincipal principal,
        UserManager<ApplicationUser> users, ResolvantaDbContext db, CancellationToken cancellationToken)
    {
        http.Response.Headers.CacheControl = "no-store";
        if (await IncidentConversation.ResolveAsync(principal, users) is not { } actor)
            return Results.Unauthorized();

        var visible = Visible(db, actor.Access).AsNoTracking();
        var page = visible;
        if (before is Guid cursor)
        {
            var boundary = await visible.Where(item => item.Id == cursor)
                .Select(item => new { item.Id, item.CreatedAt }).SingleOrDefaultAsync(cancellationToken);
            if (boundary is null)
                return Results.NotFound();
            page = page.Where(item => item.CreatedAt < boundary.CreatedAt ||
                (item.CreatedAt == boundary.CreatedAt && item.Id.CompareTo(boundary.Id) < 0));
        }

        const int pageSize = 20;
        var rows = await (from item in page
                          join incident in db.Incidents.AsNoTracking() on item.IncidentId equals incident.Id
                          orderby item.CreatedAt descending, item.Id descending
                          select new
                          {
                              item.Id, item.IncidentId, incident.Number, item.Kind, item.Status, item.CreatedAt, item.ReadAt
                          }).Take(pageSize + 1).ToListAsync(cancellationToken);
        var more = rows.Count > pageSize;
        if (more)
            rows.RemoveAt(pageSize);
        var items = rows.Select(row => new
        {
            row.Id, row.IncidentId, Code = FormattableString.Invariant($"SUP-{row.Number}"),
            row.Kind, row.Status, row.CreatedAt, row.ReadAt
        });
        return Results.Ok(new { items, nextBefore = more ? rows[^1].Id : (Guid?)null });
    }

    private static async Task<IResult> UnreadAsync(HttpContext http, ClaimsPrincipal principal,
        UserManager<ApplicationUser> users, ResolvantaDbContext db, CancellationToken cancellationToken)
    {
        http.Response.Headers.CacheControl = "no-store";
        if (await IncidentConversation.ResolveAsync(principal, users) is not { } actor)
            return Results.Unauthorized();

        var unread = await Visible(db, actor.Access).CountAsync(item => item.ReadAt == null, cancellationToken);
        return Results.Ok(new { unread });
    }

    private static async Task<IResult> ReadAsync(Guid notificationId, HttpContext http, ClaimsPrincipal principal,
        UserManager<ApplicationUser> users, ResolvantaDbContext db, TimeProvider clock, CancellationToken cancellationToken)
    {
        http.Response.Headers.CacheControl = "no-store";
        if (await IncidentConversation.ResolveAsync(principal, users) is not { } actor)
            return Results.Unauthorized();

        var query = Visible(db, actor.Access).Where(item => item.Id == notificationId);
        var now = clock.GetUtcNow();
        var updated = await query.Where(item => item.ReadAt == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.ReadAt, now), cancellationToken);
        if (updated != 0 || await query.AnyAsync(cancellationToken))
            return Results.NoContent();

        return Results.NotFound();
    }

    private static IQueryable<IncidentNotification> Visible(ResolvantaDbContext db, IncidentAccess access) =>
        db.IncidentNotifications.Where(item => item.RecipientId == access.UserId &&
            access.WithContent(db.Incidents).Any(incident => incident.Id == item.IncidentId));
}
