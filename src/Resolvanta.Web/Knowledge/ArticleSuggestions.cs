using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Resolvanta.Web.Identity;
using Resolvanta.Web.Incidents;
using Resolvanta.Web.Persistence;

namespace Resolvanta.Web.Knowledge;

internal static class ArticleSuggestions
{
    internal static async Task<IResult> FindAsync(SuggestionRequest request, HttpContext http, ClaimsPrincipal principal,
        UserManager<ApplicationUser> users, ResolvantaDbContext db, CancellationToken cancellationToken)
    {
        http.Response.Headers.CacheControl = "no-store";
        if (await IncidentConversation.ResolveAsync(principal, users) is not { } actor)
            return Results.Unauthorized();
        if (!actor.Access.CanOpen)
            return Results.Forbid();
        if (request.Title?.Length > Incident.TitleLimit || request.Description?.Length > Incident.DescriptionLimit)
            return Results.BadRequest();

        var terms = ArticleRelevance.TermsFrom(request.Title, request.Description);
        if (terms.Length == 0)
            return Results.Ok(Array.Empty<Suggestion>());

        var scope = ArticleQueries.Published(db, actor.Access, forNewIncident: true);
        var items = await ArticleRelevance.Rank(scope, terms).Take(3)
            .Select(item => new Suggestion(item.ArticleId, item.Title, item.Number, item.PublishedAt))
            .ToListAsync(cancellationToken);
        return Results.Ok(items);
    }

    internal sealed record SuggestionRequest(string? Title, string? Description);
    private sealed record Suggestion(Guid Id, string Title, int Number, DateTimeOffset PublishedAt);
}
