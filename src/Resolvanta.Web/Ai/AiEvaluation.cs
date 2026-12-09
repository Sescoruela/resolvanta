using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Resolvanta.Web.Identity;
using Resolvanta.Web.Incidents;
using Resolvanta.Web.Persistence;

namespace Resolvanta.Web.Ai;

internal static class AiEvaluation
{
    public static void MapAiEvaluation(this RouteGroupBuilder group) =>
        group.MapGet("/ia/evaluacion", ReadAsync)
            .RequireAuthorization(policy => policy.RequireRole(AccountRoles.Technician));

    private static async Task<IResult> ReadAsync(int? days, HttpContext http, ClaimsPrincipal principal,
        UserManager<ApplicationUser> users, ResolvantaDbContext db, TimeProvider clock,
        CancellationToken cancellationToken)
    {
        http.Response.Headers.CacheControl = "no-store";
        if (await IncidentConversation.ResolveAsync(principal, users) is not { } actor)
            return Results.Unauthorized();
        if (!actor.Access.Technician)
            return Results.Forbid();
        if (days is not (null or 7 or 30))
            return Results.BadRequest();

        var until = clock.GetUtcNow();
        var since = until.AddDays(-(days ?? 7));
        var models = await db.AiProposalAttempts.AsNoTracking()
            .Where(item => item.StartedAt >= since && item.StartedAt <= until)
            .GroupBy(item => new { item.Provider, item.Model })
            .OrderBy(group => group.Key.Provider).ThenBy(group => group.Key.Model)
            .Select(group => new
            {
                group.Key.Provider, group.Key.Model,
                attempts = group.Count(),
                ready = group.Count(item => item.Outcome == AiAttemptOutcome.Ready),
                noSources = group.Count(item => item.Outcome == AiAttemptOutcome.NoSources),
                failed = group.Count(item => item.Outcome == AiAttemptOutcome.Failed),
                interrupted = group.Count(item => item.Outcome == AiAttemptOutcome.Interrupted),
                running = group.Count(item => item.Outcome == AiAttemptOutcome.Running),
                manualAccepted = group.Count(item => item.Decision == AiReviewDecision.ManualAccepted),
                manualCorrected = group.Count(item => item.Decision == AiReviewDecision.ManualCorrected),
                discarded = group.Count(item => item.Decision == AiReviewDecision.Discarded),
                superseded = group.Count(item => item.Decision == AiReviewDecision.Superseded),
                autoPending = group.Count(item => item.Decision == AiReviewDecision.AutoPending),
                autoAccepted = group.Count(item => item.Decision == AiReviewDecision.AutoAccepted),
                autoNeedsCorrection = group.Count(item => item.Decision == AiReviewDecision.AutoNeedsCorrection),
                latencySamples = group.Count(item => item.LatencyMs != null),
                averageLatencyMs = group.Average(item => (double?)item.LatencyMs),
                inputSamples = group.Count(item => item.InputTokens != null),
                inputTokens = group.Sum(item => (long?)item.InputTokens),
                outputSamples = group.Count(item => item.OutputTokens != null),
                outputTokens = group.Sum(item => (long?)item.OutputTokens)
            }).ToListAsync(cancellationToken);

        var rows = models.Select(model => new
        {
            model.Provider, model.Model, model.attempts,
            outcomes = new { model.ready, model.noSources, model.failed, model.interrupted, model.running },
            reviews = new
            {
                model.manualAccepted, model.manualCorrected, model.discarded, model.superseded,
                model.autoPending, model.autoAccepted, model.autoNeedsCorrection
            },
            latency = new { samples = model.latencySamples, averageMs = model.averageLatencyMs },
            input = new { samples = model.inputSamples, tokens = model.inputSamples == 0 ? null : model.inputTokens },
            output = new { samples = model.outputSamples, tokens = model.outputSamples == 0 ? null : model.outputTokens }
        });
        return Results.Ok(new { since, until, models = rows });
    }
}
