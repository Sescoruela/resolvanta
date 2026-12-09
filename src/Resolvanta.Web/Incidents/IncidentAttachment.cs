namespace Resolvanta.Web.Incidents;

internal sealed class IncidentAttachment
{
    public Guid Id { get; init; }
    public Guid IncidentId { get; init; }
    public Guid? CommentId { get; init; }
    public IncidentComment? Comment { get; init; }
    public string Name { get; init; } = "";
    public string MediaType { get; init; } = "";
    public long Size { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset? WithdrawnAt { get; set; }
}
