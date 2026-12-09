using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Resolvanta.Web.Identity;
using Resolvanta.Web.Persistence;

namespace Resolvanta.Web.Incidents;

internal static class IncidentRelations
{
    public static void MapRelations(this RouteGroupBuilder group)
    {
        var relations = group.MapGroup("/{id:guid}/relaciones");
        relations.MapGet("", ListAsync);
        relations.MapPost("", LinkAsync);
    }

    private static async Task<IResult> ListAsync(Guid id, long? before, HttpContext http, ClaimsPrincipal principal,
        UserManager<ApplicationUser> users, ResolvantaDbContext db, CancellationToken cancellationToken)
    {
        http.Response.Headers.CacheControl = "no-store";
        if (await IncidentConversation.ResolveAsync(principal, users) is not { } actor)
            return Results.Unauthorized();
        if (!actor.Access.Technician)
            return Results.Forbid();
        if (before is <= 0)
            return Results.BadRequest();

        var source = await db.Incidents.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (source is null)
            return Results.NotFound();

        var candidates = SameScope(db.Incidents.AsNoTracking(), source);
        var links = db.IncidentRelations.AsNoTracking()
            .Where(item => item.FirstIncidentId == id || item.SecondIncidentId == id);
        var query = from link in links
                    join candidate in candidates on
                        (link.FirstIncidentId == id ? link.SecondIncidentId : link.FirstIncidentId) equals candidate.Id
                    where before == null || candidate.Number < before
                    orderby candidate.Number descending
                    select new { candidate.Id, candidate.Number, candidate.Title, candidate.Status, link.Kind };
        const int pageSize = 20;
        var rows = await query.Take(pageSize + 1).ToListAsync(cancellationToken);
        var more = rows.Count > pageSize;
        if (more)
            rows.RemoveAt(pageSize);
        var items = rows.Select(row => new RelationView(row.Id, Code(row.Number), row.Title, row.Status, row.Kind));
        return Results.Ok(new { items, nextBefore = more ? rows[^1].Number : (long?)null });
    }

    private static async Task<IResult> LinkAsync(Guid id, LinkRequest request, HttpContext http,
        ClaimsPrincipal principal, UserManager<ApplicationUser> users, ResolvantaDbContext db, TimeProvider clock,
        CancellationToken cancellationToken)
    {
        http.Response.Headers.CacheControl = "no-store";
        if (await IncidentConversation.ResolveAsync(principal, users) is not { } actor)
            return Results.Unauthorized();
        if (!actor.Access.Technician)
            return Results.Forbid();

        var code = request.Code?.Trim();
        if (code is null || !code.StartsWith("SUP-", StringComparison.OrdinalIgnoreCase) ||
            !long.TryParse(code.AsSpan(4), NumberStyles.None, CultureInfo.InvariantCulture, out var number) ||
            number <= 0 || request.Kind is not IncidentRelationKind kind || !Enum.IsDefined(kind))
            return Results.BadRequest();

        var source = await db.Incidents.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (source is null)
            return Results.NotFound();

        var target = await SameScope(db.Incidents.AsNoTracking(), source)
            .SingleOrDefaultAsync(item => item.Number == number, cancellationToken);
        if (target is null)
            return Results.NotFound();
        if (target.Id == id)
            return Results.BadRequest();

        var (first, second) = id.CompareTo(target.Id) < 0 ? (id, target.Id) : (target.Id, id);
        db.IncidentRelations.Add(new IncidentRelation
        {
            FirstIncidentId = first, SecondIncidentId = second, Kind = kind
        });
        var now = clock.GetUtcNow();
        db.IncidentEvents.AddRange(
            IncidentEvent.Capture(id, actor.User.Id, now, IncidentEventKind.RelationAdded, null,
                new { code = Code(target.Number), kind = kind.ToString() }),
            IncidentEvent.Capture(target.Id, actor.User.Id, now, IncidentEventKind.RelationAdded, null,
                new { code = Code(source.Number), kind = kind.ToString() }));
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: IncidentRelation.PairKey })
        {
            return Results.Conflict();
        }

        return Results.Json(new RelationView(target.Id, Code(target.Number), target.Title, target.Status, kind),
            statusCode: StatusCodes.Status201Created);
    }

    private static IQueryable<Incident> SameScope(IQueryable<Incident> incidents, Incident source) =>
        source.ClientCompanyId is Guid companyId
            ? incidents.Where(item => item.ClientCompanyId == companyId)
            : incidents.Where(item => item.ClientCompanyId == null && item.RequesterId == source.RequesterId);

    private static string Code(long number) => FormattableString.Invariant($"SUP-{number}");

    private sealed record RelationView(Guid Id, string Code, string Title, IncidentStatus Status, IncidentRelationKind Kind);
    internal sealed record LinkRequest(string? Code, IncidentRelationKind? Kind);
}
