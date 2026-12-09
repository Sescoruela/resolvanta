using Microsoft.EntityFrameworkCore;
using Resolvanta.Web.Persistence;

namespace Resolvanta.Web.Ai;

internal enum AiAttemptOutcome { Running, Ready, NoSources, Failed, Interrupted }
internal enum AiReviewDecision { Superseded, Discarded, ManualAccepted, ManualCorrected, AutoPending, AutoAccepted, AutoNeedsCorrection }

internal sealed class AiProposalAttempt
{
    public Guid Id { get; init; }
    public Guid IncidentId { get; init; }
    public string Provider { get; init; } = "";
    public string Model { get; init; } = "";
    public DateTimeOffset StartedAt { get; init; }
    public AiAttemptOutcome Outcome { get; set; }
    public AiReviewDecision? Decision { get; set; }
    public long? LatencyMs { get; set; }
    public int? InputTokens { get; set; }
    public int? OutputTokens { get; set; }

    public void Complete(IncidentAiProposal proposal)
    {
        Outcome = proposal.Status switch
        {
            ProposalStatus.Ready or ProposalStatus.AutoSent => AiAttemptOutcome.Ready,
            ProposalStatus.NoSources => AiAttemptOutcome.NoSources,
            _ => AiAttemptOutcome.Failed
        };
        Decision = proposal.Status == ProposalStatus.AutoSent ? AiReviewDecision.AutoPending : null;
        LatencyMs = proposal.LatencyMs;
        InputTokens = proposal.InputTokens;
        OutputTokens = proposal.OutputTokens;
    }

    public static async Task RecordDecisionAsync(ResolvantaDbContext db, IncidentAiProposal proposal,
        AiReviewDecision decision, CancellationToken cancellationToken)
    {
        if (proposal.CurrentAttemptId is Guid id &&
            await db.AiProposalAttempts.FindAsync([id], cancellationToken) is { } attempt)
            attempt.Decision = decision;
    }
}
