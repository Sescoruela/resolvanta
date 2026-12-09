using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Resolvanta.Web.Identity;
using Resolvanta.Web.Persistence;

namespace Resolvanta.Web.Incidents;

internal static class IncidentConversation
{
    private const int DefaultPageSize = 20;
    private const int MaxPageSize = 100;

    public static void MapConversation(this RouteGroupBuilder group)
    {
        var comments = group.MapGroup("/{id:guid}/comentarios");
        comments.MapGet("", ListAsync);
        comments.MapGet("/{commentId:guid}", GetAsync);
        comments.MapPost("", PostAsync);
        comments.MapPost("/{commentId:guid}/editar", EditAsync);
        group.MapGet("/{id:guid}/historial", HistoryAsync);
    }

    private static async Task<IResult> ListAsync(Guid id, int? limit, int? offset, HttpContext http,
        ClaimsPrincipal principal, UserManager<ApplicationUser> users, ResolvantaDbContext db,
        CancellationToken cancellationToken)
    {
        http.Response.Headers.CacheControl = "no-store";
        if (!ValidPage(limit, offset))
            return Results.BadRequest();
        if (await ResolveAsync(principal, users) is not { } actor)
            return Results.Unauthorized();
        if (!await CanReadAsync(actor.Access, db, id, cancellationToken))
            return Results.NotFound();

        var pageSize = limit ?? DefaultPageSize;
        var skip = offset ?? 0;
        var items = await Views(CommentScope(db, actor.Access, id).AsNoTracking()
                .OrderBy(item => item.CreatedAt).ThenBy(item => item.Id))
            .Skip(skip).Take(pageSize + 1).ToListAsync(cancellationToken);
        var more = items.Count > pageSize;
        if (more)
            items.RemoveAt(pageSize);
        return Results.Ok(new { items, nextOffset = more ? skip + pageSize : (int?)null });
    }

    private static async Task<IResult> GetAsync(Guid id, Guid commentId, HttpContext http, ClaimsPrincipal principal,
        UserManager<ApplicationUser> users, ResolvantaDbContext db, CancellationToken cancellationToken)
    {
        http.Response.Headers.CacheControl = "no-store";
        if (await ResolveAsync(principal, users) is not { } actor)
            return Results.Unauthorized();
        if (!await CanReadAsync(actor.Access, db, id, cancellationToken))
            return Results.NotFound();

        var query = CommentScope(db, actor.Access, id).AsNoTracking().Where(item => item.Id == commentId);
        var comment = await Views(query).SingleOrDefaultAsync(cancellationToken);
        return comment is null ? Results.NotFound() : Results.Ok(comment);
    }

    private static async Task<IResult> PostAsync(Guid id, PostRequest request, HttpContext http,
        ClaimsPrincipal principal, UserManager<ApplicationUser> users, ResolvantaDbContext db, TimeProvider clock,
        CancellationToken cancellationToken)
    {
        http.Response.Headers.CacheControl = "no-store";
        if (await ResolveAsync(principal, users) is not { } actor)
            return Results.Unauthorized();
        if (request.IsInternal && !actor.Access.Technician)
            return Results.Forbid();
        var body = request.Body?.Trim();
        if (body is not { Length: > 0 and <= Incident.NoteLimit })
            return Results.BadRequest();

        var incident = await actor.Access.WithContent(db.Incidents)
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (incident is null)
            return Results.NotFound();
        if (!CanWrite(incident))
            return Results.Conflict();

        var now = clock.GetUtcNow();
        var comment = AddComment(db, incident, actor.User.Id, body, request.IsInternal, now);
        var recipient = actor.Access.Technician && actor.User.Id != incident.RequesterId
            ? incident.RequesterId : incident.AssigneeId;
        var journal = PrepareCommentEvent(db, comment, recipient);
        if (!await IncidentChanges.TrySaveAsync(db, incident, journal, cancellationToken))
            return Results.Conflict();

        return Results.Created($"/api/incidencias/{id:D}/comentarios/{comment.Id:D}", View(comment, actor.User.Name));
    }

    internal static IncidentComment AddComment(ResolvantaDbContext db, Incident incident, Guid actor, string body,
        bool isInternal, DateTimeOffset now, bool automated = false, string? sourceData = null)
    {
        var comment = new IncidentComment
        {
            IncidentId = incident.Id, AuthorId = actor, Body = body, IsInternal = isInternal,
            IsAutomated = automated, SourceData = sourceData, CreatedAt = now
        };
        db.IncidentComments.Add(comment);
        return comment;
    }

    internal static IncidentEvent PrepareCommentEvent(ResolvantaDbContext db, IncidentComment comment, Guid? recipient)
    {
        var journal = IncidentEvent.Capture(comment.IncidentId, comment.AuthorId, comment.CreatedAt,
            IncidentEventKind.CommentAdded, null, new { comment.Body, comment.IsInternal, comment.IsAutomated },
            isPublic: !comment.IsInternal, commentId: comment.Id);
        if (!comment.IsInternal)
            IncidentNotifications.Enqueue(db, journal, recipient, IncidentNotificationKind.Reply);
        return journal;
    }

    private static async Task<IResult> EditAsync(Guid id, Guid commentId, EditRequest request, HttpContext http,
        ClaimsPrincipal principal, UserManager<ApplicationUser> users, ResolvantaDbContext db, TimeProvider clock,
        CancellationToken cancellationToken)
    {
        http.Response.Headers.CacheControl = "no-store";
        if (await ResolveAsync(principal, users) is not { } actor)
            return Results.Unauthorized();

        var incident = await actor.Access.WithContent(db.Incidents)
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (incident is null)
            return Results.NotFound();
        var comment = await CommentScope(db, actor.Access, id)
            .SingleOrDefaultAsync(item => item.Id == commentId, cancellationToken);
        if (comment is null)
            return Results.NotFound();
        if (comment.AuthorId != actor.User.Id)
            return Results.Forbid();

        var body = request.Body?.Trim();
        if (request.Version is null || body is not { Length: > 0 and <= Incident.NoteLimit })
            return Results.BadRequest();
        if (request.Version != comment.Version || !CanWrite(incident))
            return Results.Conflict();
        if (comment.Body == body)
            return Results.Ok(View(comment, actor.User.Name));

        var now = clock.GetUtcNow();
        var previous = new { comment.Body, comment.EditedAt };
        comment.Body = body;
        comment.EditedAt = now;
        var journal = IncidentEvent.Capture(id, actor.User.Id, now, IncidentEventKind.CommentEdited, previous,
            new { comment.Body, comment.EditedAt }, isPublic: !comment.IsInternal, commentId: comment.Id);
        if (!await IncidentChanges.TrySaveAsync(db, incident, journal, cancellationToken))
            return Results.Conflict();
        return Results.Ok(View(comment, actor.User.Name));
    }

    private static async Task<IResult> HistoryAsync(Guid id, int? limit, int? offset, HttpContext http,
        ClaimsPrincipal principal, UserManager<ApplicationUser> users, ResolvantaDbContext db,
        CancellationToken cancellationToken)
    {
        http.Response.Headers.CacheControl = "no-store";
        if (!ValidPage(limit, offset))
            return Results.BadRequest();
        if (await ResolveAsync(principal, users) is not { } actor)
            return Results.Unauthorized();
        if (!await CanReadAsync(actor.Access, db, id, cancellationToken))
            return Results.NotFound();

        var pageSize = limit ?? DefaultPageSize;
        var skip = offset ?? 0;
        var technician = actor.Access.Technician;
        var query = from entry in db.IncidentEvents.AsNoTracking()
                    where entry.IncidentId == id && (technician || entry.IsPublic)
                    join author in db.Users.AsNoTracking() on entry.ActorId equals author.Id
                    orderby entry.CreatedAt, entry.Id
                    let includeStates = entry.Kind == IncidentEventKind.StateChanged || entry.Kind == IncidentEventKind.Created
                    select new
                    {
                        entry.Id, entry.Kind, entry.ActorId, ActorName = author.Name, entry.CreatedAt,
                        entry.CommentId, entry.IsPublic, entry.PublicNote,
                        InternalNote = technician ? entry.InternalNote : null,
                        Previous = technician || includeStates ? entry.PreviousValues : null,
                        Current = technician || includeStates ? entry.NewValues : null
                    };
        var rows = await query.Skip(skip).Take(pageSize + 1).ToListAsync(cancellationToken);
        var more = rows.Count > pageSize;
        if (more)
            rows.RemoveAt(pageSize);
        var items = rows.Select(row => new HistoryView(row.Id, row.Kind, row.ActorId, row.ActorName, row.CreatedAt,
            row.CommentId, row.IsPublic, row.PublicNote, row.InternalNote,
            ReadValues(row.Previous, technician), ReadValues(row.Current, technician))).ToList();
        return Results.Ok(new { items, nextOffset = more ? skip + pageSize : (int?)null });
    }

    internal static async Task<(ApplicationUser User, IncidentAccess Access)?> ResolveAsync(
        ClaimsPrincipal principal, UserManager<ApplicationUser> users)
    {
        var user = await users.GetUserAsync(principal);
        return user is null ? null : (user, IncidentAccess.Resolve(principal, user));
    }

    internal static Task<bool> CanReadAsync(IncidentAccess access, ResolvantaDbContext db, Guid id,
        CancellationToken cancellationToken) =>
        access.WithContent(db.Incidents.AsNoTracking()).AnyAsync(item => item.Id == id, cancellationToken);

    internal static bool CanWrite(Incident incident) => incident.IsInTreatment || incident.Status == IncidentStatus.Resolved;

    private static bool ValidPage(int? limit, int? offset) =>
        limit is not (<= 0 or > MaxPageSize) && offset is not (< 0 or > int.MaxValue - MaxPageSize);

    internal static IQueryable<IncidentComment> CommentScope(ResolvantaDbContext db, IncidentAccess access, Guid id)
    {
        var technician = access.Technician;
        return db.IncidentComments.Where(comment => comment.IncidentId == id && (technician || !comment.IsInternal));
    }

    private static IQueryable<CommentView> Views(IQueryable<IncidentComment> query) =>
        query.Select(comment => new CommentView(comment.Id, comment.AuthorId, comment.Author.Name, comment.Body,
            comment.IsInternal, comment.CreatedAt, comment.EditedAt, comment.Version,
            comment.IsAutomated, comment.SourceData));

    private static CommentView View(IncidentComment comment, string authorName) =>
        new(comment.Id, comment.AuthorId, authorName, comment.Body, comment.IsInternal, comment.CreatedAt,
            comment.EditedAt, comment.Version, comment.IsAutomated, comment.SourceData);

    private static JsonElement? ReadValues(string? data, bool technician)
    {
        if (data is null)
            return null;
        var values = JsonSerializer.Deserialize<JsonElement>(data);
        if (technician)
            return values;
        return values.ValueKind == JsonValueKind.Object &&
            values.TryGetProperty("status", out var status) && status.ValueKind == JsonValueKind.String
            ? JsonSerializer.SerializeToElement(new { status = status.GetString() })
            : null;
    }

    internal sealed record PostRequest(string? Body, bool IsInternal);
    internal sealed record EditRequest(string? Body, uint? Version);

    private sealed record CommentView(Guid Id, Guid AuthorId, string AuthorName, string Body, bool IsInternal,
        DateTimeOffset CreatedAt, DateTimeOffset? EditedAt, uint Version, bool IsAutomated,
        [property: JsonIgnore] string? SourceData)
    {
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public JsonElement? Sources => SourceData is null ? null : JsonSerializer.Deserialize<JsonElement>(SourceData);
    }

    private sealed record HistoryView(Guid Id, IncidentEventKind Kind, Guid ActorId, string ActorName,
        DateTimeOffset CreatedAt, Guid? CommentId, bool IsPublic, string? PublicNote,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? InternalNote,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] JsonElement? PreviousValues,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] JsonElement? NewValues);
}
