using System.Text.Json;
using System.Text.Json.Serialization;
using Resolvanta.Web.Incidents;

namespace Resolvanta.Web.Ai;

[JsonConverter(typeof(JsonStringEnumConverter<ProposalStatus>))]
internal enum ProposalStatus { Queued, Running, Ready, NoSources, Failed, Discarded, Sent, AutoSent, Reviewed }

internal sealed class IncidentAiProposal
{
    public static readonly Guid ServiceUserId = new("4a0426fc-f19c-4c94-8a2c-f7a6eb55e0c3");

    public Guid IncidentId { get; init; }
    public ProposalStatus Status { get; set; }
    public bool Automatic { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public Guid? ClaimId { get; set; }
    public Guid? CurrentAttemptId { get; set; }
    public uint? IncidentVersion { get; set; }
    public IncidentLevel? Impact { get; set; }
    public IncidentLevel? Urgency { get; set; }
    public string? Summary { get; set; }
    public string? Draft { get; set; }
    public string? Sources { get; set; }
    public Guid? ReplyCommentId { get; set; }
    public Guid? ReviewedById { get; set; }
    public DateTimeOffset? ReviewedAt { get; set; }
    public bool? ReviewNeedsCorrection { get; set; }
    public long? LatencyMs { get; set; }
    public int? InputTokens { get; set; }
    public int? OutputTokens { get; set; }
    public uint Version { get; private set; }

    public static IncidentAiProposal Queue(Guid id, bool automatic, DateTimeOffset now) =>
        new() { IncidentId = id, Status = ProposalStatus.Queued, Automatic = automatic, UpdatedAt = now };

    public SourceReference[] References() => Sources is null ? [] :
        JsonSerializer.Deserialize<SourceReference[]>(Sources, JsonSerializerOptions.Web) ?? [];
}
