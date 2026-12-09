using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Resolvanta.Web.Identity;
using Resolvanta.Web.Persistence;

namespace Resolvanta.Web.Incidents;

internal sealed class IncidentCategory
{
    internal const int NameLimit = 80;
    internal const string NameIndex = "IX_IncidentCategories_NormalizedName";

    public Guid Id { get; init; }
    public string Name { get; set; } = "";
    public string NormalizedName { get; set; } = "";
    public bool IsActive { get; set; } = true;
    public uint Version { get; private set; }
}

internal static class IncidentCategories
{
    public static void MapCategoryAdministration(this RouteGroupBuilder admin)
    {
        admin.MapGet("/categorias", ListManagedAsync);
        admin.MapPost("/categorias", CreateAsync);
        admin.MapPost("/categorias/{id:guid}", EditAsync);
    }

    public static void MapIncidentCategories(this RouteGroupBuilder group)
    {
        group.MapGet("/categorias", ListActiveAsync);
        group.MapPost("/{id:guid}/categoria", ChangeAsync);
    }

    private static async Task<IResult> ListManagedAsync(string? q, int? offset, ResolvantaDbContext db,
        CancellationToken cancellationToken)
    {
        if (!AccountDirectory.ValidPage(q, offset))
            return Results.BadRequest();

        var query = db.IncidentCategories.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(q))
        {
            var pattern = AccountDirectory.Pattern(q);
            query = query.Where(item => EF.Functions.ILike(item.Name, pattern, "\\"));
        }

        return await AccountDirectory.PageAsync(query.OrderBy(item => item.Name).ThenBy(item => item.Id)
            .Select(item => new { item.Id, item.Name, item.IsActive, item.Version }), offset, cancellationToken);
    }

    private static async Task<IResult> CreateAsync(CreateRequest request, ResolvantaDbContext db,
        CancellationToken cancellationToken)
    {
        var name = request.Name?.Trim();
        if (name is not { Length: > 0 and <= IncidentCategory.NameLimit })
            return Results.BadRequest();

        var item = new IncidentCategory { Name = name, NormalizedName = name.ToUpperInvariant() };
        db.IncidentCategories.Add(item);
        return await SaveAsync(db, cancellationToken)
            ? Results.Json(new { item.Id, item.Name, item.IsActive, item.Version }, statusCode: StatusCodes.Status201Created)
            : Results.Conflict();
    }

    private static async Task<IResult> EditAsync(Guid id, EditRequest request, ResolvantaDbContext db,
        CancellationToken cancellationToken)
    {
        var name = request.Name?.Trim();
        if (name is not { Length: > 0 and <= IncidentCategory.NameLimit } || request.Version is null ||
            request.Active is not bool active)
            return Results.BadRequest();
        var item = await db.IncidentCategories.FindAsync([id], cancellationToken);
        if (item is null)
            return Results.NotFound();
        if (item.Version != request.Version)
            return Results.Conflict();

        item.Name = name;
        item.NormalizedName = name.ToUpperInvariant();
        item.IsActive = active;
        return await SaveAsync(db, cancellationToken) ? Results.NoContent() : Results.Conflict();
    }

    private static async Task<IResult> ListActiveAsync(HttpContext http, ClaimsPrincipal principal,
        UserManager<ApplicationUser> users, ResolvantaDbContext db, CancellationToken cancellationToken)
    {
        http.Response.Headers.CacheControl = "no-store";
        if (await IncidentConversation.ResolveAsync(principal, users) is not { } actor)
            return Results.Unauthorized();
        if (!actor.Access.CanOpen)
            return Results.Forbid();

        return Results.Ok(await db.IncidentCategories.AsNoTracking().Where(item => item.IsActive)
            .OrderBy(item => item.Name).ThenBy(item => item.Id)
            .Select(item => new { item.Id, item.Name }).ToListAsync(cancellationToken));
    }

    private static async Task<IResult> ChangeAsync(Guid id, ChangeRequest request, HttpContext http,
        ClaimsPrincipal principal, UserManager<ApplicationUser> users, ResolvantaDbContext db,
        TimeProvider clock, CancellationToken cancellationToken)
    {
        http.Response.Headers.CacheControl = "no-store";
        if (await IncidentConversation.ResolveAsync(principal, users) is not { } actor)
            return Results.Unauthorized();
        if (!actor.Access.Technician)
            return Results.Forbid();
        if (request.Version is null)
            return Results.BadRequest();

        var incident = await db.Incidents.FindAsync([id], cancellationToken);
        if (incident is null)
            return Results.NotFound();
        if (incident.Version != request.Version || !incident.IsInTreatment)
            return Results.Conflict();
        if (incident.CategoryId == request.CategoryId)
            return Results.Ok(new { incident.Version });
        if (request.CategoryId is Guid category &&
            !await db.IncidentCategories.AnyAsync(item => item.Id == category && item.IsActive, cancellationToken))
            return Results.BadRequest();

        var former = incident.CategoryId;
        incident.CategoryId = request.CategoryId;
        var journal = IncidentEvent.Capture(id, actor.User.Id, clock.GetUtcNow(), IncidentEventKind.CategoryChanged,
            new { CategoryId = former }, new { incident.CategoryId });
        return await IncidentChanges.TrySaveAsync(db, incident, journal, cancellationToken)
            ? Results.Ok(new { incident.Version }) : Results.Conflict();
    }

    private static async Task<bool> SaveAsync(ResolvantaDbContext db, CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (Exception exception) when (AccountAdministration.IsConcurrencyFailure(exception) ||
            exception is DbUpdateException { InnerException: PostgresException
                { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: IncidentCategory.NameIndex } })
        {
            return false;
        }
    }

    internal sealed record CreateRequest(string? Name);
    internal sealed record EditRequest(string? Name, bool? Active, uint? Version);
    internal sealed record ChangeRequest(Guid? CategoryId, uint? Version);
}
