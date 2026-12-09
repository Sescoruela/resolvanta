using System.Security.Claims;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Resolvanta.Web.Identity;
using Resolvanta.Web.Incidents;
using Resolvanta.Web.Persistence;

namespace Resolvanta.Web.Knowledge;

internal static partial class ArticleSuggestions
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

        var terms = Terms(request.Title).Distinct(StringComparer.OrdinalIgnoreCase).Take(5)
            .Concat(Terms(request.Description)).Distinct(StringComparer.OrdinalIgnoreCase).Take(10).ToArray();
        if (terms.Length == 0)
            return Results.Ok(Array.Empty<Suggestion>());

        var search = string.Join(" OR ", terms);
        var query = from revision in ArticleQueries.Published(db, actor.Access, forNewIncident: true)
                    let words = EF.Functions.WebSearchToTsQuery("spanish", search)
                    let title = EF.Functions.ToTsVector("spanish", revision.Title)
                    let body = EF.Functions.ToTsVector("spanish", revision.Body)
                    let titleMatches = title.Matches(words)
                    where titleMatches || body.Matches(words)
                    orderby titleMatches descending, title.Rank(words) + body.Rank(words) descending,
                        revision.PublishedAt descending, revision.ArticleId
                    select new Suggestion(revision.ArticleId, revision.Title, revision.Number, revision.PublishedAt);
        return Results.Ok(await query.Take(3).ToListAsync(cancellationToken));
    }

    private static IEnumerable<string> Terms(string? text) =>
        Word().Matches(text ?? "").Select(match => match.Value).Where(word => word.Length <= 40);

    [GeneratedRegex(@"[\p{L}\p{N}]{3,}", RegexOptions.CultureInvariant)]
    private static partial Regex Word();

    internal sealed record SuggestionRequest(string? Title, string? Description);
    private sealed record Suggestion(Guid Id, string Title, int Number, DateTimeOffset PublishedAt);
}
