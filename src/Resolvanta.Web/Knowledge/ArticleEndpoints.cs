using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Resolvanta.Web.Identity;
using Resolvanta.Web.Incidents;
using Resolvanta.Web.Persistence;

namespace Resolvanta.Web.Knowledge;

internal static class ArticleEndpoints
{
    public static void MapArticleEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/conocimiento").RequireAuthorization()
            .AddEndpointFilter(IdentityModule.ValidateCsrfAsync);
        group.MapGet("", ListAsync);
        group.MapPost("/sugerencias", ArticleSuggestions.FindAsync);
        group.MapGet("/{id:guid}", GetAsync);
        group.MapArticleManagement();
    }

    private static async Task<IResult> ListAsync(string? q, int? offset, HttpContext http, ClaimsPrincipal principal,
        UserManager<ApplicationUser> users, ResolvantaDbContext db, CancellationToken cancellationToken)
    {
        http.Response.Headers.CacheControl = "no-store";
        if (await IncidentConversation.ResolveAsync(principal, users) is not { } actor)
            return Results.Unauthorized();
        if (!ArticleQueries.ValidPage(q, offset))
            return Results.BadRequest();

        return await ArticleQueries.ListAsync(ArticleQueries.Published(db, actor.Access).Search(q), offset,
            cancellationToken);
    }

    private static async Task<IResult> GetAsync(Guid id, HttpContext http, ClaimsPrincipal principal,
        UserManager<ApplicationUser> users, ResolvantaDbContext db, CancellationToken cancellationToken)
    {
        http.Response.Headers.CacheControl = "no-store";
        if (await IncidentConversation.ResolveAsync(principal, users) is not { } actor)
            return Results.Unauthorized();

        var article = await ArticleQueries.Published(db, actor.Access)
            .Where(item => item.ArticleId == id)
            .Select(item => new { id = item.ArticleId, item.Title, item.Body, item.Number, item.PublishedAt })
            .SingleOrDefaultAsync(cancellationToken);
        return article is null ? Results.NotFound() : Results.Ok(article);
    }
}
