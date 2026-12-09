using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Resolvanta.Web.Identity;
using Resolvanta.Web.Incidents;
using Resolvanta.Web.Knowledge;
using Resolvanta.Web.Persistence;

namespace Resolvanta.Web.Ai;

internal sealed record SourceReference(Guid Id, int Number, string Title);
internal sealed record AiContext(AiInput Input, SourceReference[] Sources);

internal sealed class AiSourceContext(UserManager<ApplicationUser> users, SignInManager<ApplicationUser> signIn,
    ResolvantaDbContext db)
{
    public async Task<AiContext?> PrepareAsync(Incident incident, CancellationToken cancellationToken)
    {
        if (await RecipientScopeAsync(incident) is not { } scope)
            return null;

        var description = Limit(incident.Description, 1600);
        var terms = ArticleRelevance.TermsFrom(incident.Title, description);
        var revisions = terms.Length == 0 ? [] : await ArticleRelevance.Rank(scope, terms)
            .Take(3).ToListAsync(cancellationToken);
        var input = new AiInput(Limit(incident.Title, Incident.TitleLimit), description,
            revisions.Select(item => new AiExcerpt(item.Title, item.Number, Excerpt(item.Body, terms))).ToArray());
        return new AiContext(input,
            revisions.Select(item => new SourceReference(item.ArticleId, item.Number, item.Title)).ToArray());
    }

    public async Task<List<ArticleRevision>> ValidateAsync(Incident incident, SourceReference[] references,
        CancellationToken cancellationToken)
    {
        if (await RecipientScopeAsync(incident) is not { } scope || references.Length == 0)
            return [];

        var ids = references.Select(item => item.Id).ToArray();
        var revisions = await scope.Where(item => ids.Contains(item.ArticleId)).ToListAsync(cancellationToken);
        return revisions.Where(item => references.Any(source => source.Id == item.ArticleId &&
            source.Number == item.Number)).ToList();
    }

    private async Task<IQueryable<ArticleRevision>?> RecipientScopeAsync(Incident incident)
    {
        var requester = await users.FindByIdAsync(incident.RequesterId.ToString());
        if (requester is null || requester.ClientCompanyId != incident.ClientCompanyId ||
            !await IdentityModule.CanSignInAsync(requester, db))
            return null;

        var recipient = IncidentAccess.Resolve(await signIn.CreateUserPrincipalAsync(requester), requester);
        return recipient.CanOpen || recipient.Administrator ? ArticleQueries.Published(db, recipient, incident) : null;
    }

    private static string Excerpt(string text, string[] terms)
    {
        const int limit = 1200;
        if (text.Length <= limit)
            return text;

        var match = terms.Select(term => text.IndexOf(term, StringComparison.OrdinalIgnoreCase))
            .Where(index => index >= 0).DefaultIfEmpty(0).Min();
        var start = Math.Clamp(match - 160, 0, text.Length - limit);
        if (char.IsLowSurrogate(text[start]))
            start++;
        return Limit(text[start..], limit);
    }

    private static string Limit(string text, int length) =>
        text.Length <= length ? text : text[..(char.IsHighSurrogate(text[length - 1]) ? length - 1 : length)];
}
