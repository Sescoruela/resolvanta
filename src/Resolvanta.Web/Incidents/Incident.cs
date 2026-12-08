using System.Text.Json.Serialization;

namespace Resolvanta.Web.Incidents;

[JsonConverter(typeof(JsonStringEnumConverter<IncidentStatus>))]
internal enum IncidentStatus
{
    New
}

internal sealed class Incident
{
    public Guid Id { get; init; }
    public long Number { get; private set; }
    public string Title { get; init; } = "";
    public string Description { get; init; } = "";
    public Guid? ClientCompanyId { get; init; }
    public Guid CreatedById { get; init; }
    public Guid RequesterId { get; init; }
    public IncidentStatus Status { get; init; } = IncidentStatus.New;
    public DateTimeOffset CreatedAt { get; init; }
}

internal sealed record IncidentView(
    Guid Id,
    [property: JsonIgnore] long Number,
    IncidentStatus Status,
    Guid? ClientCompanyId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Title,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Description,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? CreatedById,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? RequesterId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? CreatedAt)
{
    public string Code => FormattableString.Invariant($"SUP-{Number}");
}
