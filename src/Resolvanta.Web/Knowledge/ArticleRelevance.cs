using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;

namespace Resolvanta.Web.Knowledge;

internal static partial class ArticleRelevance
{
    public static string[] TermsFrom(string? title, string? description) =>
        Words(title).Distinct(StringComparer.OrdinalIgnoreCase).Take(5)
            .Concat(Words(description)).Distinct(StringComparer.OrdinalIgnoreCase).Take(10).ToArray();

    public static IQueryable<ArticleRevision> Rank(IQueryable<ArticleRevision> source, string[] terms)
    {
        var search = string.Join(" OR ", terms);
        return from revision in source
               let words = EF.Functions.WebSearchToTsQuery("spanish", search)
               let title = EF.Functions.ToTsVector("spanish", revision.Title)
               let body = EF.Functions.ToTsVector("spanish", revision.Body)
               let titleMatches = title.Matches(words)
               where titleMatches || body.Matches(words)
               orderby titleMatches descending, title.Rank(words) + body.Rank(words) descending,
                   revision.PublishedAt descending, revision.ArticleId
               select revision;
    }

    private static IEnumerable<string> Words(string? text) =>
        Word().Matches(text ?? "").Select(match => match.Value).Where(word => word.Length <= 40);

    [GeneratedRegex(@"[\p{L}\p{N}]{3,}", RegexOptions.CultureInvariant)]
    private static partial Regex Word();
}
