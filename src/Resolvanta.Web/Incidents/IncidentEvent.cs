namespace Resolvanta.Web.Incidents;

internal enum IncidentEventKind
{
    AssignmentChanged, DescriptionChanged, ClassificationChanged, StateChanged
}

internal sealed class IncidentEvent
{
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
}
