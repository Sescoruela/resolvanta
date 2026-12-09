using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Resolvanta.Web.Identity;
using Resolvanta.Web.Incidents;
using Resolvanta.Web.Persistence;

namespace Resolvanta.Web.Knowledge;

internal static class ArticleManagement
{
    internal const string RevisionKey = "PK_ArticleRevisions";

    public static void MapArticleManagement(this RouteGroupBuilder group)
    {
        var management = group.MapGroup("/gestion").AddEndpointFilter(AuthorizeAsync);
        management.MapGet("", ListAsync);
        management.MapGet("/empresas", CompaniesAsync);
        management.MapPost("", CreateAsync);
        management.MapGet("/{id:guid}", GetAsync);
        management.MapPost("/{id:guid}/borrador", EditAsync);
        management.MapPost("/{id:guid}/publicar", PublishAsync);
        management.MapPost("/{id:guid}/archivar", ArchiveAsync);
        management.MapGet("/{id:guid}/versiones/{number:int}", RevisionAsync);
    }

    private static async ValueTask<object?> AuthorizeAsync(EndpointFilterInvocationContext context,
        EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        http.Response.Headers.CacheControl = "no-store";
        var users = http.RequestServices.GetRequiredService<UserManager<ApplicationUser>>();
        if (await IncidentConversation.ResolveAsync(http.User, users) is not { } actor)
            return Results.Unauthorized();
        return actor.Access.CanManage() ? await next(context) : Results.Forbid();
    }

    private static async Task<IResult> ListAsync(string? q, int? offset, ResolvantaDbContext db,
        CancellationToken cancellationToken)
    {
        if (!ArticleQueries.ValidPage(q, offset))
            return Results.BadRequest();

        var query = db.Articles.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(q))
        {
            var pattern = ArticleQueries.Pattern(q);
            query = query.Where(item => EF.Functions.ILike(item.DraftTitle, pattern, "\\"));
        }

        var skip = offset ?? 0;
        var rows = await query.OrderBy(item => item.DraftTitle).ThenBy(item => item.Id)
            .Select(item => new { item.Id, item.DraftTitle, item.Audience, item.ArchivedAt, item.PublishedNumber })
            .Skip(skip).Take(ArticleQueries.PageSize + 1).ToListAsync(cancellationToken);
        var more = rows.Count > ArticleQueries.PageSize;
        if (more)
            rows.RemoveAt(ArticleQueries.PageSize);
        return Results.Ok(new { items = rows, nextOffset = more ? skip + ArticleQueries.PageSize : (int?)null });
    }

    private static async Task<IResult> CompaniesAsync(string? q, ResolvantaDbContext db,
        CancellationToken cancellationToken)
    {
        if (!ArticleQueries.ValidPage(q, null))
            return Results.BadRequest();

        var pattern = ArticleQueries.Pattern(q ?? "");
        var rows = await db.ClientCompanies.AsNoTracking()
            .Where(item => item.IsActive && EF.Functions.ILike(item.Name, pattern, "\\"))
            .OrderBy(item => item.Name).ThenBy(item => item.Id).Take(20)
            .Select(item => new { item.Id, item.Name }).ToListAsync(cancellationToken);
        return Results.Ok(rows);
    }

    private static async Task<IResult> CreateAsync(CreateRequest request, ResolvantaDbContext db,
        CancellationToken cancellationToken)
    {
        if (request.Audience is not ArticleAudience audience || !Enum.IsDefined(audience) ||
            !ValidText(request.Title, request.Body) || request.AutoReply?.Trim().Length > Incident.NoteLimit ||
            (audience == ArticleAudience.Client) != request.ClientCompanyId.HasValue)
            return Results.BadRequest();

        if (request.ClientCompanyId is Guid company &&
            !await db.ClientCompanies.AnyAsync(item => item.Id == company && item.IsActive, cancellationToken))
            return Results.NotFound();

        var article = new Article
        {
            Audience = audience, ClientCompanyId = request.ClientCompanyId,
            DraftTitle = request.Title!.Trim(), DraftBody = request.Body!.Trim(),
            DraftAutoReply = string.IsNullOrWhiteSpace(request.AutoReply) ? null : request.AutoReply.Trim()
        };
        db.Articles.Add(article);
        await db.SaveChangesAsync(cancellationToken);
        return Results.Created($"/api/conocimiento/gestion/{article.Id:D}", new { article.Id, article.Version });
    }

    private static async Task<IResult> GetAsync(Guid id, ResolvantaDbContext db, CancellationToken cancellationToken)
    {
        var article = await db.Articles.AsNoTracking().Where(item => item.Id == id)
            .Select(item => new
            {
                item.Id, item.Audience, item.ClientCompanyId, item.DraftTitle, item.DraftBody, item.DraftPending,
                item.DraftAutoReply,
                item.PublishedNumber, item.ArchivedAt, item.Version,
                companyName = db.ClientCompanies.Where(company => company.Id == item.ClientCompanyId)
                    .Select(company => company.Name).FirstOrDefault()
            }).SingleOrDefaultAsync(cancellationToken);
        if (article is null)
            return Results.NotFound();
        return Results.Ok(article);
    }

    private static async Task<IResult> EditAsync(Guid id, EditRequest request, ResolvantaDbContext db,
        CancellationToken cancellationToken)
    {
        if (!ValidText(request.Title, request.Body) || request.AutoReply?.Trim().Length > Incident.NoteLimit)
            return Results.BadRequest();
        var article = await db.Articles.FindAsync([id], cancellationToken);
        if (ValidateWrite(article, request.Version) is { } problem)
            return problem;

        var title = request.Title!.Trim();
        var body = request.Body!.Trim();
        var reply = request.AutoReply is null ? article!.DraftAutoReply
            : string.IsNullOrWhiteSpace(request.AutoReply) ? null : request.AutoReply.Trim();
        if (article!.DraftTitle != title || article.DraftBody != body || article.DraftAutoReply != reply)
        {
            article.DraftTitle = title;
            article.DraftBody = body;
            article.DraftAutoReply = reply;
            article.DraftPending = true;
        }

        return await SaveAsync(db, article, cancellationToken);
    }

    private static async Task<IResult> PublishAsync(Guid id, VersionRequest request, HttpContext http,
        UserManager<ApplicationUser> users, ResolvantaDbContext db, TimeProvider clock,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(users.GetUserId(http.User), out var actorId))
            return Results.Unauthorized();

        var article = await db.Articles.FindAsync([id], cancellationToken);
        if (ValidateWrite(article, request.Version) is { } problem)
            return problem;
        if (!article!.DraftPending)
            return Results.Conflict();

        var number = (article.PublishedNumber ?? 0) + 1;
        db.ArticleRevisions.Add(new ArticleRevision
        {
            ArticleId = id, Number = number, Title = article.DraftTitle, Body = article.DraftBody, AuthorId = actorId,
            PublishedAt = clock.GetUtcNow(), AutoReply = article.DraftAutoReply
        });
        article.PublishedNumber = number;
        article.DraftPending = false;
        return await SaveAsync(db, article, cancellationToken);
    }

    private static async Task<IResult> ArchiveAsync(Guid id, VersionRequest request,
        ResolvantaDbContext db, TimeProvider clock, CancellationToken cancellationToken)
    {
        var article = await db.Articles.FindAsync([id], cancellationToken);
        if (ValidateWrite(article, request.Version) is { } problem)
            return problem;

        article!.ArchivedAt = clock.GetUtcNow();
        return await SaveAsync(db, article, cancellationToken);
    }

    private static async Task<IResult> RevisionAsync(Guid id, int number, ResolvantaDbContext db,
        CancellationToken cancellationToken)
    {
        var revision = await db.ArticleRevisions.AsNoTracking()
            .Where(item => item.ArticleId == id && item.Number == number)
            .Select(item => new
            {
                id = item.ArticleId, item.Number, item.Title, item.Body, item.AuthorId, item.PublishedAt, item.AutoReply,
                authorName = db.Users.Where(user => user.Id == item.AuthorId).Select(user => user.Name).FirstOrDefault()
            }).SingleOrDefaultAsync(cancellationToken);
        return revision is null ? Results.NotFound() : Results.Ok(revision);
    }

    private static bool ValidText(string? title, string? body) =>
        title?.Trim().Length is > 0 and <= Article.TitleLimit && body?.Trim().Length is > 0 and <= Article.BodyLimit;

    private static IResult? ValidateWrite(Article? item, uint? expectedVersion)
    {
        if (item is null)
            return Results.NotFound();
        if (expectedVersion is null)
            return Results.BadRequest();
        return item.Version != expectedVersion || item.ArchivedAt != null ? Results.Conflict() : null;
    }

    private static async Task<IResult> SaveAsync(ResolvantaDbContext db, Article item,
        CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return Results.Ok(new { item.Version, item.PublishedNumber, item.DraftPending, item.ArchivedAt });
        }
        catch (DbUpdateConcurrencyException)
        {
            return Results.Conflict();
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: RevisionKey })
        {
            return Results.Conflict();
        }
    }

    internal sealed record CreateRequest(string? Title, string? Body, ArticleAudience? Audience, Guid? ClientCompanyId, string? AutoReply);
    internal sealed record EditRequest(uint? Version, string? Title, string? Body, string? AutoReply);
    internal sealed record VersionRequest(uint? Version);
}
