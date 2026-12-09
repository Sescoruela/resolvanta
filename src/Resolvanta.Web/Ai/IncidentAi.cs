using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Resolvanta.Web.Identity;
using Resolvanta.Web.Incidents;
using Resolvanta.Web.Knowledge;
using Resolvanta.Web.Persistence;

namespace Resolvanta.Web.Ai;

internal static class IncidentAi
{
    public static void AddIncidentAi(this WebApplicationBuilder builder)
    {
        builder.Services.AddSingleton(AiOptions.Read(builder.Configuration.GetSection("Ai")));
        builder.Services.AddSingleton<AiCallBudget>();
        builder.Services.AddHttpClient<IIncidentAiProvider, OpenAiIncidentProvider>(client =>
            {
                client.Timeout = Timeout.InfiniteTimeSpan;
                client.MaxResponseContentBufferSize = 256 * 1024;
            })
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
            .RemoveAllLoggers();
    }

    public static void MapIncidentAi(this RouteGroupBuilder group)
    {
        group.MapPost("/{id:guid}/ia/comprobar-fuentes", CheckAsync)
            .RequireAuthorization(policy => policy.RequireRole(AccountRoles.Technician));
    }

    private static async Task<IResult> CheckAsync(Guid id, HttpContext http, ClaimsPrincipal principal,
        UserManager<ApplicationUser> users, SignInManager<ApplicationUser> signIn, ResolvantaDbContext db,
        IIncidentAiProvider provider, CancellationToken cancellationToken)
    {
        http.Response.Headers.CacheControl = "no-store";
        if (await IncidentConversation.ResolveAsync(principal, users) is not { } actor)
            return Results.Unauthorized();
        if (!actor.Access.Technician)
            return Results.Forbid();

        var incident = await db.Incidents.AsNoTracking().Where(item => item.Id == id)
            .Select(item => new { item.Title, item.Description, item.RequesterId, item.ClientCompanyId })
            .SingleOrDefaultAsync(cancellationToken);
        if (incident is null)
            return Results.NotFound();
        if (!provider.IsAvailable)
            return Failure("providerUnavailable", StatusCodes.Status503ServiceUnavailable);

        var requester = await users.FindByIdAsync(incident.RequesterId.ToString());
        if (requester is null || requester.ClientCompanyId != incident.ClientCompanyId ||
            !await IdentityModule.CanSignInAsync(requester, db))
            return Failure("recipientUnavailable", StatusCodes.Status409Conflict);

        var recipient = IncidentAccess.Resolve(await signIn.CreateUserPrincipalAsync(requester), requester);
        if (!(recipient.CanOpen || recipient.Administrator))
            return Failure("recipientUnavailable", StatusCodes.Status409Conflict);

        var description = Limit(incident.Description, 1600);
        var terms = ArticleRelevance.TermsFrom(incident.Title, description);
        var scope = ArticleQueries.Published(db, recipient, forNewIncident: true);
        var revisions = terms.Length == 0 ? [] : await ArticleRelevance.Rank(scope, terms)
            .Take(3).ToListAsync(cancellationToken);
        if (revisions.Count == 0)
            return Results.Ok(new { status = "noSources", sources = Array.Empty<SourceReference>() });

        var input = new AiInput(Limit(incident.Title, 160), description,
            revisions.Select(item => new AiExcerpt(item.Title, item.Number, Excerpt(item.Body, terms))).ToArray());
        var result = await provider.CheckSourcesAsync(input, cancellationToken);
        return result.Outcome switch
        {
            AiOutcome.Completed => Results.Ok(new
            {
                status = "completed", result.Text, result.Usage,
                sources = revisions.Select(item => new SourceReference(item.ArticleId, item.Number, item.Title))
            }),
            AiOutcome.RateLimited => Failure("rateLimited", StatusCodes.Status429TooManyRequests),
            AiOutcome.TimedOut => Failure("providerTimeout", StatusCodes.Status504GatewayTimeout),
            _ => Failure("providerUnavailable", StatusCodes.Status503ServiceUnavailable)
        };
    }

    private static IResult Failure(string status, int code) => Results.Json(new { status }, statusCode: code);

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

    private sealed record SourceReference(Guid Id, int Number, string Title);
}
