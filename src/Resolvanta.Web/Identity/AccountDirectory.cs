using System.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Resolvanta.Web.Ai;
using Resolvanta.Web.Persistence;

namespace Resolvanta.Web.Identity;

internal static class AccountDirectory
{
    private const int PageSize = 20;

    public static void MapDirectory(this RouteGroupBuilder admin)
    {
        admin.MapGet("/clientes", ListCompaniesAsync);
        admin.MapPost("/clientes/{id:guid}/estado", SetCompanyStateAsync);
        admin.MapGet("/usuarios", ListUsersAsync);
        admin.MapPost("/usuarios/{id:guid}/roles", SetRolesAsync);
        admin.MapPost("/usuarios/{id:guid}/reactivar", ReactivateAsync);
    }

    private static async Task<IResult> ListCompaniesAsync(string? q, bool? active, int? offset,
        ResolvantaDbContext db, CancellationToken cancellationToken)
    {
        if (!ValidPage(q, offset))
            return Results.BadRequest();

        var query = db.ClientCompanies.AsNoTracking();
        if (active is bool state)
            query = query.Where(item => item.IsActive == state);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var pattern = Pattern(q);
            query = query.Where(item => EF.Functions.ILike(item.Name, pattern, "\\"));
        }

        return await PageAsync(query.OrderBy(item => item.Name).ThenBy(item => item.Id)
            .Select(item => new { item.Id, item.Name, item.IsActive }), offset, cancellationToken);
    }

    private static async Task<IResult> ListUsersAsync(string? q, int? offset, ResolvantaDbContext db,
        CancellationToken cancellationToken)
    {
        if (!ValidPage(q, offset))
            return Results.BadRequest();

        var query = db.Users.AsNoTracking().Where(user => user.Id != IncidentAiProposal.ServiceUserId);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var pattern = Pattern(q);
            query = query.Where(user => EF.Functions.ILike(user.Name, pattern, "\\") ||
                EF.Functions.ILike(user.Email!, pattern, "\\"));
        }

        var rows = query.OrderBy(user => user.Name).ThenBy(user => user.Id).Select(user => new
        {
            user.Id, user.Name, user.Email, user.Status, user.ClientCompanyId, user.InvitationSentAt, user.ActivatedAt,
            CompanyName = user.ClientCompany == null ? null : user.ClientCompany.Name,
            CompanyActive = user.ClientCompany == null ? (bool?)null : user.ClientCompany.IsActive,
            Roles = (from member in db.UserRoles
                     join role in db.Roles on member.RoleId equals role.Id
                     where member.UserId == user.Id
                     orderby role.Name
                     select role.Name).ToArray()
        });
        return await PageAsync(rows, offset, cancellationToken);
    }

    private static async Task<IResult> SetCompanyStateAsync(Guid id, CompanyStateRequest request,
        ResolvantaDbContext db, CancellationToken cancellationToken)
    {
        if (request.Active is not bool active)
            return Results.BadRequest();

        try
        {
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
            var company = await db.ClientCompanies.SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
            if (company is null)
                return Results.NotFound();
            if (company.IsActive == active)
                return Results.NoContent();

            company.IsActive = active;
            if (!active)
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    UPDATE resolvanta."AspNetUsers"
                    SET "SecurityStamp" = gen_random_uuid()::text, "ConcurrencyStamp" = gen_random_uuid()::text
                    WHERE "ClientCompanyId" = {id}
                    """, cancellationToken);

            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return Results.NoContent();
        }
        catch (Exception exception) when (AccountAdministration.IsConcurrencyFailure(exception))
        {
            return Results.Conflict();
        }
    }

    private static async Task<IResult> SetRolesAsync(Guid id, RolesRequest request, UserManager<ApplicationUser> users,
        ResolvantaDbContext db, CancellationToken cancellationToken)
    {
        if (id == IncidentAiProposal.ServiceUserId)
            return Results.NotFound();
        try
        {
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
            var user = await users.FindByIdAsync(id.ToString());
            if (user is null)
                return Results.NotFound();
            if (AccountAdministration.ValidRoles(request.Roles, user.ClientCompanyId) is not { } roles)
                return Results.BadRequest();

            var current = await users.GetRolesAsync(user);
            var additions = roles.Except(current, StringComparer.Ordinal).ToArray();
            var removals = current.Except(roles, StringComparer.Ordinal).ToArray();
            if (additions.Length == 0 && removals.Length == 0)
                return Results.NoContent();
            if (removals.Contains(AccountRoles.Administrator) &&
                !await AccountAdministration.CanRemoveAdministratorAsync(user, users))
                return Results.Conflict();

            var result = await users.AddToRolesAsync(user, additions);
            if (!result.Succeeded)
                return AccountEndpoints.IdentityError(result);
            result = await users.RemoveFromRolesAsync(user, removals);
            if (!result.Succeeded)
                return AccountEndpoints.IdentityError(result);
            result = await users.UpdateSecurityStampAsync(user);
            if (!result.Succeeded)
                return AccountEndpoints.IdentityError(result);

            await transaction.CommitAsync(cancellationToken);
            return Results.NoContent();
        }
        catch (Exception exception) when (AccountAdministration.IsConcurrencyFailure(exception))
        {
            return Results.Conflict();
        }
    }

    private static async Task<IResult> ReactivateAsync(Guid id, UserManager<ApplicationUser> users,
        ResolvantaDbContext db, IAccountMailer mailer, TimeProvider clock, CancellationToken cancellationToken)
    {
        if (id == IncidentAiProposal.ServiceUserId)
            return Results.NotFound();

        var user = await users.FindByIdAsync(id.ToString());
        if (user is null)
            return Results.NotFound();
        if (user.Status != AccountStatus.Disabled || (user.ClientCompanyId is Guid company &&
            !await db.ClientCompanies.AnyAsync(item => item.Id == company && item.IsActive, cancellationToken)))
            return Results.Conflict();

        user.Status = AccountStatus.PendingActivation;
        user.PasswordHash = null;
        user.EmailConfirmed = false;
        user.InvitationSentAt = null;
        user.AccessFailedCount = 0;
        user.LockoutEnd = null;
        var result = await users.UpdateSecurityStampAsync(user);
        if (!result.Succeeded)
            return AccountEndpoints.IdentityError(result);

        var invitationSent = await AccountAdministration.SendActivationAsync(user, users, mailer, clock, cancellationToken);
        return Results.Ok(new { invitationSent });
    }

    internal static bool ValidPage(string? q, int? offset) =>
        q?.Trim().Length is not > 200 && offset is not (< 0 or > int.MaxValue - PageSize - 1);

    internal static string Pattern(string q) =>
        "%" + q.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";

    internal static async Task<IResult> PageAsync<T>(IQueryable<T> query, int? offset, CancellationToken cancellationToken)
    {
        var skip = offset ?? 0;
        var rows = await query.Skip(skip).Take(PageSize + 1).ToListAsync(cancellationToken);
        var more = rows.Count > PageSize;
        if (more)
            rows.RemoveAt(PageSize);
        return Results.Ok(new { items = rows, nextOffset = more ? skip + PageSize : (int?)null });
    }

    internal sealed record CompanyStateRequest(bool? Active);
    internal sealed record RolesRequest(string[]? Roles);
}
