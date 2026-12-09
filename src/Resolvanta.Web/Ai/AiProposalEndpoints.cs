using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Resolvanta.Web.Identity;
using Resolvanta.Web.Incidents;
using Resolvanta.Web.Persistence;

namespace Resolvanta.Web.Ai;

internal static class AiProposalEndpoints
{
    internal const string ProposalKey = "PK_IncidentAiProposals";

    public static void MapProposals(this RouteGroupBuilder group)
    {
        var proposals = group.MapGroup("/{id:guid}/ia/propuesta")
            .RequireAuthorization(policy => policy.RequireRole(AccountRoles.Technician))
            .AddEndpointFilter(AuthorizeAsync);
        proposals.MapGet("", GetAsync);
        proposals.MapPost("/generar", GenerateAsync);
        proposals.MapPost("/descartar", DiscardAsync);
        proposals.MapPost("/enviar", SendAsync);
        proposals.MapPost("/revisar", ReviewAsync);
    }

    private static async ValueTask<object?> AuthorizeAsync(EndpointFilterInvocationContext context,
        EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        http.Response.Headers.CacheControl = "no-store";
        var users = http.RequestServices.GetRequiredService<UserManager<ApplicationUser>>();
        var actor = await IncidentConversation.ResolveAsync(http.User, users);
        if (actor is null)
            return Results.Unauthorized();
        return actor.Value.Access.Technician ? await next(context) : Results.Forbid();
    }

    private static async Task<IResult> GetAsync(Guid id, ResolvantaDbContext db, CancellationToken cancellationToken)
    {
        if (!await db.Incidents.AsNoTracking().AnyAsync(item => item.Id == id, cancellationToken))
            return Results.NotFound();
        var proposal = await db.IncidentAiProposals.AsNoTracking().SingleOrDefaultAsync(item => item.IncidentId == id,
            cancellationToken);
        if (proposal is null)
            return Results.Ok(new { status = "Idle" });

        return Results.Ok(new
        {
            proposal.Status, proposal.Version, proposal.Impact, proposal.Urgency, proposal.Summary, proposal.Draft,
            sources = proposal.References(), proposal.ReplyCommentId, proposal.ReviewedAt, proposal.ReviewNeedsCorrection, proposal.LatencyMs,
            proposal.InputTokens, proposal.OutputTokens
        });
    }

    private static async Task<IResult> GenerateAsync(Guid id, VersionRequest request, ResolvantaDbContext db,
        IIncidentAiProvider provider, TimeProvider clock, CancellationToken cancellationToken)
    {
        var incident = await db.Incidents.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (incident is null)
            return Results.NotFound();
        if (!IncidentConversation.CanWrite(incident))
            return Results.Conflict();
        if (!provider.IsAvailable)
            return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);

        var proposal = await db.IncidentAiProposals.FindAsync([id], cancellationToken);
        var now = clock.GetUtcNow();
        if (proposal is null)
            db.IncidentAiProposals.Add(IncidentAiProposal.Queue(id, false, now));
        else
        {
            if (proposal.Status is ProposalStatus.Queued or ProposalStatus.Running)
                return Results.Accepted();
            if (proposal.Version != request.Version ||
                proposal.Status is ProposalStatus.Sent or ProposalStatus.AutoSent or ProposalStatus.Reviewed)
                return Results.Conflict();

            if (proposal.Status == ProposalStatus.Ready)
                await AiProposalAttempt.RecordDecisionAsync(db, proposal, AiReviewDecision.Superseded, cancellationToken);
            proposal.CurrentAttemptId = null;
            proposal.Status = ProposalStatus.Queued;
            proposal.Automatic = false;
            proposal.UpdatedAt = now;
            proposal.ClaimId = null;
            proposal.IncidentVersion = null;
            proposal.Draft = null;
            proposal.Sources = null;
            proposal.Summary = null;
            proposal.Impact = null;
            proposal.Urgency = null;
            proposal.InputTokens = null;
            proposal.OutputTokens = null;
            proposal.LatencyMs = null;
        }

        return await SaveAsync(db, cancellationToken) ? Results.Accepted() : Results.Conflict();
    }

    private static async Task<IResult> DiscardAsync(Guid id, VersionRequest request, ResolvantaDbContext db,
        TimeProvider clock, CancellationToken cancellationToken)
    {
        var proposal = await db.IncidentAiProposals.FindAsync([id], cancellationToken);
        if (proposal is null)
            return Results.NotFound();
        if (proposal.Version != request.Version || proposal.Status != ProposalStatus.Ready)
            return Results.Conflict();

        await AiProposalAttempt.RecordDecisionAsync(db, proposal, AiReviewDecision.Discarded, cancellationToken);
        proposal.Status = ProposalStatus.Discarded;
        proposal.UpdatedAt = clock.GetUtcNow();
        return await SaveAsync(db, cancellationToken) ? Results.NoContent() : Results.Conflict();
    }

    private static async Task<IResult> SendAsync(Guid id, SendRequest request, HttpContext http,
        UserManager<ApplicationUser> users, ResolvantaDbContext db, AiSourceContext sources, TimeProvider clock,
        CancellationToken cancellationToken)
    {
        var body = request.Body?.Trim();
        if (body is not { Length: > 0 and <= Incident.NoteLimit })
            return Results.BadRequest();

        var proposal = await db.IncidentAiProposals.FindAsync([id], cancellationToken);
        var incident = await db.Incidents.FindAsync([id], cancellationToken);
        if (proposal is null || incident is null)
            return Results.NotFound();
        if (proposal.Version != request.Version || proposal.Status != ProposalStatus.Ready ||
            incident.Version != proposal.IncidentVersion || !IncidentConversation.CanWrite(incident))
            return Results.Conflict();

        var references = proposal.References();
        if (references.Length == 0 || (await sources.ValidateAsync(incident, references, cancellationToken)).Count != references.Length)
            return Results.Conflict();

        if (!Guid.TryParse(users.GetUserId(http.User), out var actor))
            return Results.Unauthorized();

        var now = clock.GetUtcNow();
        var comment = IncidentConversation.AddComment(db, incident, actor, body, false, now, sourceData: proposal.Sources);
        await AiProposalAttempt.RecordDecisionAsync(db, proposal,
            body == proposal.Draft ? AiReviewDecision.ManualAccepted : AiReviewDecision.ManualCorrected, cancellationToken);
        proposal.Status = ProposalStatus.Sent;
        proposal.ReplyCommentId = comment.Id;
        proposal.ReviewedById = actor;
        proposal.ReviewedAt = now;
        proposal.UpdatedAt = now;
        var journal = IncidentConversation.PrepareCommentEvent(db, comment, incident.RequesterId);
        return await IncidentChanges.TrySaveAsync(db, incident, journal, cancellationToken)
            ? Results.NoContent() : Results.Conflict();
    }

    private static async Task<IResult> ReviewAsync(Guid id, ReviewRequest request, HttpContext http,
        UserManager<ApplicationUser> users, ResolvantaDbContext db, TimeProvider clock, CancellationToken cancellationToken)
    {
        var proposal = await db.IncidentAiProposals.FindAsync([id], cancellationToken);
        if (proposal is null)
            return Results.NotFound();
        if (proposal.Version != request.Version || proposal.Status != ProposalStatus.AutoSent)
            return Results.Conflict();

        if (!Guid.TryParse(users.GetUserId(http.User), out var actor))
            return Results.Unauthorized();

        proposal.ReviewNeedsCorrection = request.NeedsCorrection ?? false;
        await AiProposalAttempt.RecordDecisionAsync(db, proposal, proposal.ReviewNeedsCorrection.Value
            ? AiReviewDecision.AutoNeedsCorrection : AiReviewDecision.AutoAccepted, cancellationToken);
        proposal.Status = ProposalStatus.Reviewed;
        proposal.ReviewedAt = clock.GetUtcNow();
        proposal.UpdatedAt = proposal.ReviewedAt.Value;
        proposal.ReviewedById = actor;
        return await SaveAsync(db, cancellationToken) ? Results.NoContent() : Results.Conflict();
    }

    private static async Task<bool> SaveAsync(ResolvantaDbContext db, CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            return false;
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: ProposalKey })
        {
            return false;
        }
    }

    internal sealed record VersionRequest(uint? Version);
    internal sealed record ReviewRequest(uint? Version, bool? NeedsCorrection);
    internal sealed record SendRequest(uint? Version, string? Body);
}
