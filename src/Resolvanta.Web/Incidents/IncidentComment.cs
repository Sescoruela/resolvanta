using Resolvanta.Web.Identity;

namespace Resolvanta.Web.Incidents;

internal sealed class IncidentComment
{
    public Guid Id { get; init; }
    public Guid IncidentId { get; init; }
    public Guid AuthorId { get; init; }
    public ApplicationUser Author { get; init; } = null!;
    public string Body { get; set; } = "";
    public bool IsInternal { get; init; }
    public bool IsAutomated { get; init; }
    public string? SourceData { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset? EditedAt { get; set; }
    public uint Version { get; private set; }
}
