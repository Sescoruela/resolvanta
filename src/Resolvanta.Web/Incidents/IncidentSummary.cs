using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Resolvanta.Web.Identity;
using Resolvanta.Web.Persistence;

namespace Resolvanta.Web.Incidents;

internal static class IncidentSummary
{
    public static void MapSummary(this RouteGroupBuilder group) => group.MapGet("/panel", ReadAsync);

    private static async Task<IResult> ReadAsync(HttpContext http, ClaimsPrincipal principal,
        UserManager<ApplicationUser> users, ResolvantaDbContext db, CancellationToken cancellationToken)
    {
        http.Response.Headers.CacheControl = "no-store";
        if (await IncidentConversation.ResolveAsync(principal, users) is not { } actor)
            return Results.Unauthorized();

        var source = db.Incidents.AsNoTracking();
        var access = actor.Access;
        var countsScope = access.Administrator ? source : access.WithContent(source);
        var counts = await countsScope.GroupBy(item => item.Status)
            .Select(group => new { status = group.Key, count = group.Count() })
            .ToDictionaryAsync(item => item.status, item => item.count, cancellationToken);
        var states = Enum.GetValues<IncidentStatus>()
            .Select(status => new { status, count = counts.GetValueOrDefault(status) });

        Times? times = null;
        if (access.Technician || (!access.Administrator && (access.Customer || access.Employee)))
        {
            times = await access.WithContent(source)
                .GroupBy(_ => 1)
                .Select(group => new Times(
                    new Duration(group.Count(item => item.ResolvedAt != null),
                        group.Average(item => item.ResolvedAt == null ? (double?)null :
                            (item.ResolvedAt.Value - item.CreatedAt).TotalSeconds)),
                    new Duration(group.Count(item => item.ClosedAt != null),
                        group.Average(item => item.ClosedAt == null ? (double?)null :
                            (item.ClosedAt.Value - item.CreatedAt).TotalSeconds))))
                .SingleOrDefaultAsync(cancellationToken)
                ?? new Times(new Duration(0, null), new Duration(0, null));
        }

        return Results.Ok(new { states, times });
    }

    private sealed record Times(Duration Resolution, Duration Closure);
    private sealed record Duration(int Sample, double? AverageSeconds);
}
