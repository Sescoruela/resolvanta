using System.Text.Json.Serialization;

namespace Resolvanta.Web.Knowledge;

[JsonConverter(typeof(JsonStringEnumConverter<ArticleAudience>))]
internal enum ArticleAudience
{
    Internal, Shared, Client
}

internal sealed class Article
{
    public const int TitleLimit = 160;
    public const int BodyLimit = 20000;

    public Guid Id { get; init; }
    public ArticleAudience Audience { get; init; }
    public Guid? ClientCompanyId { get; init; }
    public string DraftTitle { get; set; } = "";
    public string DraftBody { get; set; } = "";
    public string? DraftAutoReply { get; set; }
    public bool DraftPending { get; set; } = true;
    public int? PublishedNumber { get; set; }
    public DateTimeOffset? ArchivedAt { get; set; }
    public uint Version { get; private set; }
}

internal sealed class ArticleRevision
{
    public Guid ArticleId { get; init; }
    public int Number { get; init; }
    public string Title { get; init; } = "";
    public string Body { get; init; } = "";
    public string? AutoReply { get; init; }
    public Guid AuthorId { get; init; }
    public DateTimeOffset PublishedAt { get; init; }
}

internal sealed class IncidentArticleLink
{
    public const string PairKey = "PK_IncidentArticleLinks";

    public Guid IncidentId { get; init; }
    public Guid ArticleId { get; init; }
}
