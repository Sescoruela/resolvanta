using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Resolvanta.Web.Identity;
using Resolvanta.Web.Persistence;

namespace Resolvanta.Web.Incidents;

internal static class IncidentAttachments
{
    public static void MapAttachments(this RouteGroupBuilder group)
    {
        var attachments = group.MapGroup("/{id:guid}/adjuntos");
        attachments.MapGet("", ListAsync);
        attachments.MapPost("", UploadAsync);
        attachments.MapGet("/{attachmentId:guid}", DownloadAsync);
        attachments.MapPost("/{attachmentId:guid}/retirar", WithdrawAsync);
    }

    private static async Task<IResult> ListAsync(Guid id, HttpContext http, ClaimsPrincipal principal,
        UserManager<ApplicationUser> users, ResolvantaDbContext db, IncidentAttachmentStorage storage,
        CancellationToken cancellationToken)
    {
        NoStore(http);
        if (await IncidentConversation.ResolveAsync(principal, users) is not { } actor)
            return Results.Unauthorized();
        if (!await IncidentConversation.CanReadAsync(actor.Access, db, id, cancellationToken))
            return Results.NotFound();

        var items = await Visible(db, actor.Access, id).OrderBy(item => item.CreatedAt).ThenBy(item => item.Id)
            .Select(item => new AttachmentView(item.Id, item.CommentId, item.Name, item.Size))
            .ToListAsync(cancellationToken);
        return Results.Ok(new { items, storage.MaxBytes, storage.MaxFiles });
    }

    private static async Task<IResult> UploadAsync(Guid id, Guid? commentId, HttpContext http,
        ClaimsPrincipal principal, UserManager<ApplicationUser> users, ResolvantaDbContext db,
        IncidentAttachmentStorage storage, TimeProvider clock, ILogger<IncidentAttachmentStorage> logger,
        CancellationToken cancellationToken)
    {
        NoStore(http);
        if (await IncidentConversation.ResolveAsync(principal, users) is not { } actor)
            return Results.Unauthorized();
        var incident = await actor.Access.WithContent(db.Incidents).SingleOrDefaultAsync(item => item.Id == id,
            cancellationToken);
        if (incident is null)
            return Results.NotFound();
        if (!IncidentConversation.CanWrite(incident))
            return Results.Conflict();
        var comment = commentId is null ? null : await IncidentConversation.CommentScope(db, actor.Access, id)
            .AsNoTracking().SingleOrDefaultAsync(item => item.Id == commentId, cancellationToken);
        if (commentId is not null && comment is null)
            return Results.NotFound();

        var name = IncidentAttachmentStorage.ReadName(http.Request.Headers["X-Attachment-Name"].ToString());
        if (name is null)
            return Results.BadRequest();
        if (http.Request.ContentLength > storage.MaxBytes)
            return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
        if (await db.IncidentAttachments.CountAsync(item => item.IncidentId == id && item.WithdrawnAt == null,
            cancellationToken) >= storage.MaxFiles)
            return Results.Conflict(new { message = "Se ha alcanzado el límite de adjuntos de la incidencia." });

        var attachmentId = Guid.NewGuid();
        try
        {
            var staged = await storage.StageAsync(attachmentId, name, http.Request.Body, cancellationToken);
            if (staged.Error != 0)
                return Results.StatusCode(staged.Error);

            var now = clock.GetUtcNow();
            var attachment = new IncidentAttachment
            {
                Id = attachmentId, IncidentId = id, CommentId = commentId,
                Name = name, MediaType = staged.MediaType!, Size = staged.Size, CreatedAt = now
            };
            var journal = IncidentEvent.Capture(id, actor.User.Id, now, IncidentEventKind.AttachmentAdded,
                null, new { attachmentId, name, staged.Size }, isPublic: comment?.IsInternal != true,
                commentId: commentId);
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            db.IncidentAttachments.Add(attachment);
            if (!await IncidentChanges.TrySaveAsync(db, incident, journal, cancellationToken))
                return Results.Conflict();

            storage.Publish(attachmentId);
            // Once publication starts, complete the transaction even if the request disconnects.
            await transaction.CommitAsync(CancellationToken.None);
            return Results.Created($"/api/incidencias/{id:D}/adjuntos/{attachmentId:D}",
                new AttachmentView(attachmentId, commentId, name, staged.Size));
        }
        finally
        {
            storage.Delete(attachmentId, logger, temporary: true);
        }
    }

    private static async Task<IResult> DownloadAsync(Guid id, Guid attachmentId, HttpContext http,
        ClaimsPrincipal principal, UserManager<ApplicationUser> users, ResolvantaDbContext db,
        IncidentAttachmentStorage storage, CancellationToken cancellationToken)
    {
        NoStore(http);
        if (await IncidentConversation.ResolveAsync(principal, users) is not { } actor)
            return Results.Unauthorized();
        if (!await IncidentConversation.CanReadAsync(actor.Access, db, id, cancellationToken))
            return Results.NotFound();
        var attachment = await Visible(db, actor.Access, id).SingleOrDefaultAsync(item => item.Id == attachmentId,
            cancellationToken);
        if (attachment is null || storage.Open(attachmentId) is not { } file)
            return Results.NotFound();
        return Results.File(file, attachment.MediaType, attachment.Name);
    }

    private static async Task<IResult> WithdrawAsync(Guid id, Guid attachmentId, WithdrawRequest request,
        HttpContext http, ClaimsPrincipal principal, UserManager<ApplicationUser> users, ResolvantaDbContext db,
        IncidentAttachmentStorage storage, TimeProvider clock, ILogger<IncidentAttachmentStorage> logger,
        CancellationToken cancellationToken)
    {
        NoStore(http);
        if (await IncidentConversation.ResolveAsync(principal, users) is not { } actor)
            return Results.Unauthorized();
        if (!actor.Access.Technician)
            return Results.Forbid();
        var reason = request.Reason?.Trim();
        if (reason is not { Length: > 0 and <= Incident.NoteLimit })
            return Results.BadRequest();
        var incident = await actor.Access.WithContent(db.Incidents).SingleOrDefaultAsync(item => item.Id == id,
            cancellationToken);
        if (incident is null)
            return Results.NotFound();
        var attachment = await db.IncidentAttachments.SingleOrDefaultAsync(item =>
            item.IncidentId == id && item.Id == attachmentId, cancellationToken);
        if (attachment is null)
            return Results.NotFound();

        if (attachment.WithdrawnAt is null)
        {
            var now = clock.GetUtcNow();
            attachment.WithdrawnAt = now;
            var journal = IncidentEvent.Capture(id, actor.User.Id, now, IncidentEventKind.AttachmentWithdrawn,
                new { attachmentId, attachment.Name }, new { withdrawnAt = now }, internalNote: reason,
                commentId: attachment.CommentId);
            if (!await IncidentChanges.TrySaveAsync(db, incident, journal, cancellationToken))
                return Results.Conflict();
        }

        return storage.Delete(attachmentId, logger)
            ? Results.NoContent()
            : Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
    }

    private static IQueryable<IncidentAttachment> Visible(ResolvantaDbContext db, IncidentAccess access, Guid id) =>
        db.IncidentAttachments.AsNoTracking().Where(item => item.IncidentId == id && item.WithdrawnAt == null &&
            (access.Technician || item.Comment == null || !item.Comment.IsInternal));

    private static void NoStore(HttpContext http)
    {
        http.Response.Headers.CacheControl = "private, no-store";
        http.Response.Headers["X-Content-Type-Options"] = "nosniff";
    }

    private sealed record AttachmentView(Guid Id, Guid? CommentId, string Name, long Size);
    internal sealed record WithdrawRequest(string? Reason);
}
