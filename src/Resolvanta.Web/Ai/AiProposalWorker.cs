using System.Diagnostics;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Resolvanta.Web.Incidents;
using Resolvanta.Web.Persistence;

namespace Resolvanta.Web.Ai;

internal sealed class AiProposalWorker(IServiceScopeFactory scopes, AiOptions options,
    TimeProvider clock, ILogger<AiProposalWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.CanUseOpenAi)
            return;

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<AiProposalProcessor>().ProcessNextAsync(stoppingToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogWarning("No se pudo procesar una propuesta de IA ({FailureType}).", exception.GetType().Name);
            }

            await Task.Delay(TimeSpan.FromSeconds(2), clock, stoppingToken);
        }
    }
}

internal sealed class AiProposalProcessor(ResolvantaDbContext db, AiSourceContext sources, IIncidentAiProvider provider,
    AiOptions options, TimeProvider clock)
{
    public async Task ProcessNextAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var expired = now.AddMinutes(-2);
        var proposal = await db.IncidentAiProposals.Where(item => item.Status == ProposalStatus.Queued ||
                (item.Status == ProposalStatus.Running && item.UpdatedAt < expired))
            .OrderBy(item => item.UpdatedAt).ThenBy(item => item.IncidentId).FirstOrDefaultAsync(cancellationToken);
        if (proposal is null)
            return;

        if (proposal.Status == ProposalStatus.Running && proposal.CurrentAttemptId is Guid previousId &&
            await db.AiProposalAttempts.FindAsync([previousId], cancellationToken) is { Outcome: AiAttemptOutcome.Running } previous)
            previous.Outcome = AiAttemptOutcome.Interrupted;

        var claim = Guid.NewGuid();
        var id = proposal.IncidentId;
        db.AiProposalAttempts.Add(new AiProposalAttempt
        {
            Id = claim, IncidentId = id, StartedAt = now, Provider = "OpenAI", Model = options.Model!,
            Outcome = AiAttemptOutcome.Running
        });
        proposal.Status = ProposalStatus.Running;
        proposal.ClaimId = claim;
        proposal.CurrentAttemptId = claim;
        proposal.UpdatedAt = now;
        if (!await SaveAsync(cancellationToken))
            return;

        db.ChangeTracker.Clear();
        var timer = Stopwatch.StartNew();
        var snapshot = await db.Incidents.AsNoTracking().SingleAsync(item => item.Id == id, cancellationToken);
        var context = provider.IsAvailable && IncidentConversation.CanWrite(snapshot)
            ? await sources.PrepareAsync(snapshot, cancellationToken) : null;
        var result = context is { Sources.Length: > 0 }
            ? await provider.ProposeAsync(context.Input, cancellationToken) : null;

        var current = await db.IncidentAiProposals.SingleOrDefaultAsync(item =>
            item.IncidentId == id && item.ClaimId == claim && item.Status == ProposalStatus.Running, cancellationToken);
        if (current is null)
            return;

        var attempt = await db.AiProposalAttempts.SingleAsync(item => item.Id == claim, cancellationToken);
        current.UpdatedAt = clock.GetUtcNow();
        current.ClaimId = null;
        current.IncidentVersion = snapshot.Version;
        current.LatencyMs = timer.ElapsedMilliseconds;
        current.InputTokens = result?.Usage?.InputTokens;
        current.OutputTokens = result?.Usage?.OutputTokens;
        current.Status = ProposalStatus.Failed;
        if (context is not null && (result is null || result.Outcome == AiOutcome.Completed))
        {
            if (context.Sources.Length == 0)
                current.Status = ProposalStatus.NoSources;
            else if (Parse(result?.Text, context.Sources.Length) is { } draft)
            {
                Store(current, draft, context.Sources);
                if (await TryAutoSendAsync(current, claim, attempt, draft, cancellationToken))
                    return;
            }
        }

        attempt.Complete(current);
        await SaveAsync(cancellationToken);
    }

    private async Task<bool> TryAutoSendAsync(IncidentAiProposal proposal, Guid claim, AiProposalAttempt attempt, GeneratedDraft draft,
        CancellationToken cancellationToken)
    {
        if (!options.AutoReplyEnabled || !proposal.Automatic || proposal.Status != ProposalStatus.Ready ||
            draft.Complexity != "Simple" || draft.Impact != "Low" || draft.Urgency != "Low")
            return false;

        var references = proposal.References();
        if (references.Length != 1)
            return false;

        var incident = await db.Incidents.SingleAsync(item => item.Id == proposal.IncidentId, cancellationToken);
        if (incident.Status != IncidentStatus.New || incident.UpdatedAt is not null || incident.Version != proposal.IncidentVersion)
            return false;

        var revisions = await sources.ValidateAsync(incident, references, cancellationToken);
        if (revisions.Count != 1 || string.IsNullOrWhiteSpace(revisions[0].AutoReply))
            return false;

        var comment = IncidentConversation.AddComment(db, incident, IncidentAiProposal.ServiceUserId,
            revisions[0].AutoReply!, false, proposal.UpdatedAt, automated: true, sourceData: proposal.Sources);
        proposal.Status = ProposalStatus.AutoSent;
        proposal.ReplyCommentId = comment.Id;
        attempt.Complete(proposal);
        var journal = IncidentConversation.PrepareCommentEvent(db, comment, incident.RequesterId);
        if (!await IncidentChanges.TrySaveAsync(db, incident, journal, cancellationToken))
        {
            db.ChangeTracker.Clear();
            var latest = await db.IncidentAiProposals.SingleOrDefaultAsync(item => item.IncidentId == incident.Id &&
                item.Status == ProposalStatus.Running && item.ClaimId == claim,
                cancellationToken);
            if (latest is not null)
            {
                Store(latest, draft, references, alreadySelected: true);
                latest.ClaimId = null;
                latest.UpdatedAt = clock.GetUtcNow();
                latest.IncidentVersion = proposal.IncidentVersion;
                latest.LatencyMs = proposal.LatencyMs;
                latest.InputTokens = proposal.InputTokens;
                latest.OutputTokens = proposal.OutputTokens;
                var retained = await db.AiProposalAttempts.FindAsync([claim], cancellationToken);
                retained?.Complete(latest);
                await SaveAsync(cancellationToken);
            }
        }

        return true;
    }

    private static GeneratedDraft? Parse(string? json, int sourceCount)
    {
        if (json is null)
            return null;
        try
        {
            var draft = JsonSerializer.Deserialize<GeneratedDraft>(json, JsonSerializerOptions.Web);
            if (draft is null || draft.Summary?.Trim().Length is not (> 0 and <= 600) ||
                draft.Body is null || draft.Body.Length > Incident.NoteLimit ||
                draft.Complexity is not ("Simple" or "Complex" or "Insufficient") ||
                draft.Impact is not ("Low" or "Medium" or "High") || draft.Urgency is not ("Low" or "Medium" or "High") ||
                draft.SourceIndexes is null || draft.SourceIndexes.Length > sourceCount ||
                draft.SourceIndexes.Distinct().Count() != draft.SourceIndexes.Length ||
                draft.SourceIndexes.Any(index => index < 1 || index > sourceCount))
                return null;
            return draft;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static void Store(IncidentAiProposal target, GeneratedDraft draft, SourceReference[] available,
        bool alreadySelected = false)
    {
        var supported = draft.Complexity != "Insufficient" && draft.SourceIndexes.Length > 0 &&
            !string.IsNullOrWhiteSpace(draft.Body);
        target.Status = supported ? ProposalStatus.Ready : ProposalStatus.NoSources;
        target.Draft = supported ? draft.Body.Trim() : null;
        target.Summary = draft.Summary.Trim();
        target.Impact = Enum.Parse<IncidentLevel>(draft.Impact);
        target.Urgency = Enum.Parse<IncidentLevel>(draft.Urgency);
        target.Sources = supported ? JsonSerializer.Serialize(alreadySelected ? available :
            draft.SourceIndexes.Select(index => available[index - 1]).ToArray(), JsonSerializerOptions.Web) : null;
    }

    private async Task<bool> SaveAsync(CancellationToken cancellationToken)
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
    }

    private sealed record GeneratedDraft(string Complexity, string Impact, string Urgency, string Summary, string Body,
        int[] SourceIndexes);
}
