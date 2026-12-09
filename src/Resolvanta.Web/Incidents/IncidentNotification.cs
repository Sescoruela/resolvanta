using System.Text.Json.Serialization;

namespace Resolvanta.Web.Incidents;

[JsonConverter(typeof(JsonStringEnumConverter<IncidentNotificationKind>))]
internal enum IncidentNotificationKind
{
    Assigned, Reply, StatusChanged
}

internal sealed class IncidentNotification
{
    public Guid Id { get; init; }
    public Guid IncidentId { get; init; }
    public Guid RecipientId { get; init; }
    public IncidentNotificationKind Kind { get; init; }
    public IncidentStatus? Status { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset? ReadAt { get; set; }
}
