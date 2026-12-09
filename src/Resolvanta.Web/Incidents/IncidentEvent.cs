using System.Text.Json;
using System.Text.Json.Serialization;

namespace Resolvanta.Web.Incidents;

[JsonConverter(typeof(JsonStringEnumConverter<IncidentEventKind>))]
internal enum IncidentEventKind
{
    AssignmentChanged, DescriptionChanged, ClassificationChanged, StateChanged,
    Created, CommentAdded, CommentEdited, AttachmentAdded, AttachmentWithdrawn, RelationAdded, CategoryChanged
}

internal sealed class IncidentEvent
{
    private static readonly JsonSerializerOptions AuditJson = new(JsonSerializerDefaults.Web);

    public Guid Id { get; init; }
    public Guid IncidentId { get; init; }
    public Guid ActorId { get; init; }
    public IncidentEventKind Kind { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public string PreviousValues { get; init; } = "{}";
    public string NewValues { get; init; } = "{}";
    public bool IsPublic { get; init; }
    public string? PublicNote { get; init; }
    public string? InternalNote { get; init; }
    public Guid? CommentId { get; init; }

    public static IncidentEvent Capture(Guid incidentId, Guid actorId, DateTimeOffset now, IncidentEventKind kind,
        object? previous, object updated, bool isPublic = false, string? publicNote = null,
        string? internalNote = null, Guid? commentId = null) => new()
    {
        IncidentId = incidentId,
        ActorId = actorId,
        CreatedAt = now,
        Kind = kind,
        PreviousValues = previous is null ? "{}" : JsonSerializer.Serialize(previous, AuditJson),
        NewValues = JsonSerializer.Serialize(updated, AuditJson),
        IsPublic = isPublic,
        PublicNote = publicNote,
        InternalNote = internalNote,
        CommentId = commentId
    };
}
