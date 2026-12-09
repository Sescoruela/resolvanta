using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Resolvanta.Web.Identity;
using Resolvanta.Web.Persistence;

namespace Resolvanta.Web.Incidents;

internal static class IncidentChanges
{
    public static void MapChanges(this RouteGroupBuilder group)
    {
        group.MapPost("/{id:guid}/asignar", AssignAsync);
        group.MapPost("/{id:guid}/editar", EditAsync);
        group.MapPost("/{id:guid}/prioridad", ClassifyAsync);
        group.MapPost("/{id:guid}/estado", TransitionAsync);
    }

    private static async Task<IResult> AssignAsync(Guid id, AssignmentRequest request, HttpContext http,
        ClaimsPrincipal principal, UserManager<ApplicationUser> users, ResolvantaDbContext db, TimeProvider clock,
        CancellationToken cancellationToken)
    {
        http.Response.Headers.CacheControl = "no-store";
        var user = await users.GetUserAsync(principal);
        if (user is null)
            return Results.Unauthorized();

        var access = IncidentAccess.Resolve(principal, user);
        if (!access.Administrator && (!access.Technician || request.AssigneeId != user.Id))
            return Results.Forbid();
        if (request.AssigneeId == Guid.Empty)
            return Results.BadRequest();

        var incident = await db.Incidents.SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (ValidateWrite(incident, request.Version) is { } problem)
            return problem;
        if (!incident!.IsInTreatment || (!access.Administrator && incident.AssigneeId is not null))
            return Results.Conflict();

        var assignee = request.AssigneeId == user.Id ? user : await users.FindByIdAsync(request.AssigneeId.ToString());
        if (assignee is null || assignee.ClientCompanyId is not null ||
            !await IdentityModule.CanSignInAsync(assignee, db) ||
            !await users.IsInRoleAsync(assignee, AccountRoles.Technician))
            return Results.BadRequest();

        if (incident.AssigneeId == assignee.Id)
            return Updated(incident);

        var previous = new { incident.AssigneeId };
        incident.AssigneeId = assignee.Id;
        return await SaveAsync(db, incident, access.UserId, clock.GetUtcNow(), IncidentEventKind.AssignmentChanged,
            previous, new { incident.AssigneeId }, cancellationToken);
    }

    private static async Task<IResult> EditAsync(Guid id, EditRequest request, HttpContext http, ClaimsPrincipal principal,
        UserManager<ApplicationUser> users, ResolvantaDbContext db, TimeProvider clock, CancellationToken cancellationToken)
    {
        http.Response.Headers.CacheControl = "no-store";
        var user = await users.GetUserAsync(principal);
        if (user is null)
            return Results.Unauthorized();

        var access = IncidentAccess.Resolve(principal, user);
        var incident = await access.WithContent(db.Incidents)
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (incident is not null && incident.CreatedById != user.Id)
            return Results.Forbid();
        if (ValidateWrite(incident, request.Version) is { } problem)
            return problem;
        if (incident!.Status != IncidentStatus.New)
            return Results.Conflict();

        var title = request.Title?.Trim();
        var description = request.Description?.Trim();
        if (title is not { Length: > 0 and <= Incident.TitleLimit } ||
            description is not { Length: > 0 and <= Incident.DescriptionLimit })
            return Results.BadRequest();

        if (incident.Title == title && incident.Description == description)
            return Updated(incident);

        var previous = new { incident.Title, incident.Description };
        incident.Title = title;
        incident.Description = description;
        return await SaveAsync(db, incident, access.UserId, clock.GetUtcNow(), IncidentEventKind.DescriptionChanged,
            previous, new { incident.Title, incident.Description }, cancellationToken);
    }

    private static async Task<IResult> ClassifyAsync(Guid id, ClassificationRequest request, HttpContext http,
        ClaimsPrincipal principal, UserManager<ApplicationUser> users, ResolvantaDbContext db, TimeProvider clock,
        CancellationToken cancellationToken)
    {
        http.Response.Headers.CacheControl = "no-store";
        var user = await users.GetUserAsync(principal);
        if (user is null)
            return Results.Unauthorized();
        if (!IncidentAccess.Resolve(principal, user).Technician)
            return Results.Forbid();

        if (request.Impact is not IncidentLevel impact || !Enum.IsDefined(impact) ||
            request.Urgency is not IncidentLevel urgency || !Enum.IsDefined(urgency) ||
            (request.Priority is IncidentPriority proposed && !Enum.IsDefined(proposed)))
            return Results.BadRequest();

        var calculated = (impact, urgency) switch
        {
            (IncidentLevel.High, IncidentLevel.High) => IncidentPriority.Critical,
            (IncidentLevel.High, IncidentLevel.Medium) or (IncidentLevel.Medium, IncidentLevel.High) => IncidentPriority.High,
            (IncidentLevel.High, IncidentLevel.Low) or (IncidentLevel.Medium, IncidentLevel.Medium)
                or (IncidentLevel.Low, IncidentLevel.High) => IncidentPriority.Medium,
            _ => IncidentPriority.Low
        };
        var priority = request.Priority ?? calculated;
        var reason = request.Reason?.Trim();
        if (priority != calculated && reason is not { Length: > 0 and <= Incident.NoteLimit })
            return Results.BadRequest();

        var incident = await db.Incidents.SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (ValidateWrite(incident, request.Version) is { } problem)
            return problem;
        if (!incident!.IsInTreatment)
            return Results.Conflict();

        var previous = Classification(incident);
        incident.Impact = impact;
        incident.Urgency = urgency;
        incident.CalculatedPriority = calculated;
        incident.Priority = priority;
        return await SaveAsync(db, incident, user.Id, clock.GetUtcNow(), IncidentEventKind.ClassificationChanged,
            previous, Classification(incident), cancellationToken, internalNote: priority != calculated ? reason : null);
    }

    private static async Task<IResult> TransitionAsync(Guid id, TransitionRequest request, HttpContext http,
        ClaimsPrincipal principal, UserManager<ApplicationUser> users, ResolvantaDbContext db, TimeProvider clock,
        CancellationToken cancellationToken)
    {
        http.Response.Headers.CacheControl = "no-store";
        var user = await users.GetUserAsync(principal);
        if (user is null)
            return Results.Unauthorized();
        if (!IncidentAccess.Resolve(principal, user).Technician)
            return Results.Forbid();
        if (request.Status is not IncidentStatus target || !Enum.IsDefined(target))
            return Results.BadRequest();

        var incident = await db.Incidents.SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (ValidateWrite(incident, request.Version) is { } problem)
            return problem;

        var needsDetail = (incident!.Status, target) switch
        {
            (IncidentStatus.New or IncidentStatus.WaitingForRequester, IncidentStatus.InProgress) => (bool?)false,
            (IncidentStatus.InProgress, IncidentStatus.WaitingForRequester or IncidentStatus.Resolved) => true,
            (IncidentStatus.Resolved, IncidentStatus.Closed) => true,
            (IncidentStatus.Resolved or IncidentStatus.Closed, IncidentStatus.InProgress) => true,
            (IncidentStatus.New or IncidentStatus.InProgress or IncidentStatus.WaitingForRequester, IncidentStatus.Cancelled) => true,
            _ => null
        };
        if (needsDetail is null)
            return Results.Conflict();

        var detail = request.Detail?.Trim();
        if (detail is { Length: > Incident.NoteLimit } || (needsDetail.Value && string.IsNullOrEmpty(detail)))
            return Results.BadRequest();

        var now = clock.GetUtcNow();
        var previous = State(incident);
        var reopening = incident.Status is IncidentStatus.Resolved or IncidentStatus.Closed &&
            target == IncidentStatus.InProgress;

        incident.Status = target;
        incident.PendingInformation = target == IncidentStatus.WaitingForRequester ? detail : null;
        switch (target)
        {
            case IncidentStatus.Resolved:
                incident.Solution = detail;
                incident.ResolvedAt = now;
                break;
            case IncidentStatus.Closed:
                incident.ClosedAt = now;
                break;
            case IncidentStatus.InProgress when reopening:
                incident.Solution = null;
                incident.ResolvedAt = null;
                incident.ClosedAt = null;
                break;
        }

        var publicDetail = target is IncidentStatus.WaitingForRequester or IncidentStatus.Resolved;
        return await SaveAsync(db, incident, user.Id, now, IncidentEventKind.StateChanged, previous, State(incident),
            cancellationToken, isPublic: true, publicNote: publicDetail ? detail : null,
            internalNote: publicDetail || string.IsNullOrEmpty(detail) ? null : detail);
    }

    private static object State(Incident incident) =>
        new { incident.Status, incident.Solution, incident.PendingInformation, incident.ResolvedAt, incident.ClosedAt };

    private static object Classification(Incident incident) =>
        new { incident.Impact, incident.Urgency, incident.CalculatedPriority, incident.Priority };

    private static IResult? ValidateWrite(Incident? incident, uint? expectedVersion)
    {
        if (incident is null)
            return Results.NotFound();
        if (expectedVersion is null)
            return Results.BadRequest();
        return expectedVersion != incident.Version ? Results.Conflict() : null;
    }

    private static async Task<IResult> SaveAsync(ResolvantaDbContext db, Incident incident, Guid actorId, DateTimeOffset now,
        IncidentEventKind kind, object previous, object updated, CancellationToken cancellationToken,
        bool isPublic = false, string? publicNote = null, string? internalNote = null)
    {
        var entry = IncidentEvent.Capture(incident.Id, actorId, now, kind, previous, updated,
            isPublic, publicNote, internalNote);
        return await TrySaveAsync(db, incident, entry, cancellationToken) ? Updated(incident) : Results.Conflict();
    }

    internal static async Task<bool> TrySaveAsync(ResolvantaDbContext db, Incident incident, IncidentEvent entry,
        CancellationToken cancellationToken)
    {
        incident.UpdatedAt = entry.CreatedAt;
        db.Entry(incident).Property(item => item.UpdatedAt).IsModified = true;
        db.IncidentEvents.Add(entry);
        switch (entry.Kind)
        {
            case IncidentEventKind.AssignmentChanged:
                IncidentNotifications.Enqueue(db, entry, incident.AssigneeId, IncidentNotificationKind.Assigned);
                break;
            case IncidentEventKind.StateChanged:
                IncidentNotifications.Enqueue(db, entry, incident.RequesterId, IncidentNotificationKind.StatusChanged,
                    incident.Status);
                break;
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            return false;
        }
    }

    private static IResult Updated(Incident incident) => Results.Ok(new { incident.Version });

    internal sealed record AssignmentRequest(uint? Version, Guid AssigneeId);
    internal sealed record EditRequest(uint? Version, string? Title, string? Description);
    internal sealed record ClassificationRequest(uint? Version, IncidentLevel? Impact, IncidentLevel? Urgency,
        IncidentPriority? Priority, string? Reason);
    internal sealed record TransitionRequest(uint? Version, IncidentStatus? Status, string? Detail);
}
