using System.Text.Json.Serialization;

namespace Resolvanta.Web.Incidents;

[JsonConverter(typeof(JsonStringEnumConverter<IncidentRelationKind>))]
internal enum IncidentRelationKind
{
    Duplicate, Related
}

internal sealed class IncidentRelation
{
    public const string PairKey = "PK_IncidentRelations";

    public Guid FirstIncidentId { get; init; }
    public Guid SecondIncidentId { get; init; }
    public IncidentRelationKind Kind { get; init; }
}
