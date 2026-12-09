using Microsoft.EntityFrameworkCore;
using Resolvanta.Web.Incidents;
using Resolvanta.Web.Persistence;

namespace Resolvanta.Web.Knowledge;

internal static class ArticleQueries
{
    public const int PageSize = 20;

    public static bool CanManage(this IncidentAccess access) => access.Technician || access.Administrator;

    public static IQueryable<ArticleRevision> Published(ResolvantaDbContext db, IncidentAccess access,
        Incident? incident = null, bool forNewIncident = false)
    {
        var installation = access.CanManage();
        var internalAccount = installation || access.Employee;
        var shared = internalAccount || access.Customer;
        var companyId = access.CompanyId;
        var customer = access.Customer;
        var allowed = db.Articles.AsNoTracking().Where(article => article.ArchivedAt == null &&
            ((shared && article.Audience == ArticleAudience.Shared) ||
             (internalAccount && article.Audience == ArticleAudience.Internal) ||
             (article.Audience == ArticleAudience.Client &&
              (installation || (customer && article.ClientCompanyId == companyId)))));

        if (incident is not null || forNewIncident)
        {
            var incidentCompany = incident is null ? access.CompanyId : incident.ClientCompanyId;
            allowed = allowed.Where(article => article.Audience != ArticleAudience.Client ||
                article.ClientCompanyId == incidentCompany);
        }

        return from article in allowed
               join revision in db.ArticleRevisions.AsNoTracking()
                   on new { ArticleId = article.Id, Number = article.PublishedNumber }
                   equals new { revision.ArticleId, Number = (int?)revision.Number }
               select revision;
    }

    public static IQueryable<ArticleRevision> Search(this IQueryable<ArticleRevision> source, string? term)
    {
        if (string.IsNullOrWhiteSpace(term))
            return source;
        var pattern = Pattern(term);
        return source.Where(item => EF.Functions.ILike(item.Title, pattern, "\\") ||
            EF.Functions.ILike(item.Body, pattern, "\\"));
    }

    public static bool ValidPage(string? term, int? offset) =>
        term?.Trim().Length is not > Article.TitleLimit && offset is not (< 0 or > int.MaxValue - PageSize - 1);

    public static string Pattern(string value) =>
        "%" + value.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";

    public static async Task<IResult> ListAsync(IQueryable<ArticleRevision> source, int? offset,
        CancellationToken cancellationToken)
    {
        var skip = offset ?? 0;
        var rows = await source.OrderByDescending(item => item.PublishedAt).ThenBy(item => item.ArticleId)
            .Select(item => new { id = item.ArticleId, item.Title, item.Number, item.PublishedAt })
            .Skip(skip).Take(PageSize + 1).ToListAsync(cancellationToken);
        var more = rows.Count > PageSize;
        if (more)
            rows.RemoveAt(PageSize);
        return Results.Ok(new { items = rows, nextOffset = more ? skip + PageSize : (int?)null });
    }
}
