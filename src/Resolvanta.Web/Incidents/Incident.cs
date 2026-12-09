using System.Text.Json.Serialization;

namespace Resolvanta.Web.Incidents;

[JsonConverter(typeof(JsonStringEnumConverter<IncidentStatus>))]
internal enum IncidentStatus
{
    New, InProgress, WaitingForRequester, Resolved, Closed, Cancelled
}

[JsonConverter(typeof(JsonStringEnumConverter<IncidentLevel>))]
internal enum IncidentLevel
{
    Low, Medium, High
}

[JsonConverter(typeof(JsonStringEnumConverter<IncidentPriority>))]
internal enum IncidentPriority
{
    Low, Medium, High, Critical
}

internal sealed class Incident
{
    public const int TitleLimit = 160;
    public const int DescriptionLimit = 8000;
    public const int NoteLimit = 4000;

    public Guid Id { get; init; }
    public long Number { get; private set; }
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public Guid? ClientCompanyId { get; init; }
    public Guid CreatedById { get; init; }
    public Guid RequesterId { get; init; }
    public IncidentStatus Status { get; set; } = IncidentStatus.New;
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset? UpdatedAt { get; set; }
    public DateTimeOffset? ResolvedAt { get; set; }
    public DateTimeOffset? ClosedAt { get; set; }
    public Guid? AssigneeId { get; set; }
    public Guid? CategoryId { get; set; }
    public IncidentLevel? Impact { get; set; }
    public IncidentLevel? Urgency { get; set; }
    public IncidentPriority? CalculatedPriority { get; set; }
    public IncidentPriority? Priority { get; set; }
    public string? Solution { get; set; }
    public string? PendingInformation { get; set; }
    public uint Version { get; private set; }

    public bool IsInTreatment =>
        Status is IncidentStatus.New or IncidentStatus.InProgress or IncidentStatus.WaitingForRequester;
}

internal sealed record IncidentView(
    Guid Id,
    [property: JsonIgnore] long Number,
    IncidentStatus Status,
    Guid? ClientCompanyId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ClientCompanyName,
    Guid? AssigneeId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? AssigneeName,
    uint Version,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Title,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Description,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? CreatedById,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? RequesterId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? CreatedAt,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IncidentLevel? Impact,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IncidentLevel? Urgency,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IncidentPriority? CalculatedPriority,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IncidentPriority? Priority,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Solution,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? PendingInformation,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? CategoryId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? CategoryName)
{
    public string Code => FormattableString.Invariant($"SUP-{Number}");
}
