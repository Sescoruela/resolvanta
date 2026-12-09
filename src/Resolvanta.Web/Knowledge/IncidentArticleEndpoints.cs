using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Resolvanta.Web.Identity;
using Resolvanta.Web.Incidents;
using Resolvanta.Web.Persistence;

namespace Resolvanta.Web.Knowledge;

internal static class IncidentArticleEndpoints
{
    public static void MapIncidentArticles(this RouteGroupBuilder group)
    {
        var articles = group.MapGroup("/{id:guid}/articulos");
        articles.MapGet("", ListAsync);
        articles.MapGet("/disponibles", CandidatesAsync);
        articles.MapPost("", LinkAsync);
    }

    private static async Task<IResult> ListAsync(Guid id, int? offset, HttpContext http, ClaimsPrincipal principal,
        UserManager<ApplicationUser> users, ResolvantaDbContext db, CancellationToken cancellationToken)
    {
        http.Response.Headers.CacheControl = "no-store";
        if (await IncidentConversation.ResolveAsync(principal, users) is not { } actor)
            return Results.Unauthorized();
        if (!ArticleQueries.ValidPage(null, offset))
            return Results.BadRequest();

        var incident = await actor.Access.WithContent(db.Incidents.AsNoTracking())
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (incident is null)
            return Results.NotFound();
        var linked = db.IncidentArticleLinks.AsNoTracking().Where(item => item.IncidentId == id)
            .Select(item => item.ArticleId);
        return await ArticleQueries.ListAsync(ArticleQueries.Published(db, actor.Access, incident)
            .Where(item => linked.Contains(item.ArticleId)), offset, cancellationToken);
    }

    private static async Task<IResult> CandidatesAsync(Guid id, string? q, int? offset, HttpContext http,
        ClaimsPrincipal principal, UserManager<ApplicationUser> users, ResolvantaDbContext db,
        CancellationToken cancellationToken)
    {
        http.Response.Headers.CacheControl = "no-store";
        if (await IncidentConversation.ResolveAsync(principal, users) is not { } actor)
            return Results.Unauthorized();
        if (!actor.Access.Technician)
            return Results.Forbid();
        if (!ArticleQueries.ValidPage(q, offset))
            return Results.BadRequest();

        var incident = await actor.Access.WithContent(db.Incidents.AsNoTracking())
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (incident is null)
            return Results.NotFound();

        var linked = db.IncidentArticleLinks.AsNoTracking().Where(item => item.IncidentId == id)
            .Select(item => item.ArticleId);
        return await ArticleQueries.ListAsync(ArticleQueries.Published(db, actor.Access, incident).Search(q)
            .Where(item => !linked.Contains(item.ArticleId)), offset, cancellationToken);
    }

    private static async Task<IResult> LinkAsync(Guid id, LinkRequest request, HttpContext http, ClaimsPrincipal principal,
        UserManager<ApplicationUser> users, ResolvantaDbContext db, CancellationToken cancellationToken)
    {
        http.Response.Headers.CacheControl = "no-store";
        if (await IncidentConversation.ResolveAsync(principal, users) is not { } actor)
            return Results.Unauthorized();
        if (!actor.Access.Technician)
            return Results.Forbid();
        if (request.ArticleId == Guid.Empty)
            return Results.BadRequest();

        var incident = await actor.Access.WithContent(db.Incidents.AsNoTracking())
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (incident is null || !await ArticleQueries.Published(db, actor.Access, incident)
            .AnyAsync(item => item.ArticleId == request.ArticleId, cancellationToken))
            return Results.NotFound();

        db.IncidentArticleLinks.Add(new IncidentArticleLink { IncidentId = id, ArticleId = request.ArticleId });
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: IncidentArticleLink.PairKey })
        {
            return Results.Conflict();
        }

        return Results.NoContent();
    }

    internal sealed record LinkRequest(Guid ArticleId);
}
