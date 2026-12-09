using System.Data;
using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Resolvanta.Web.Ai;
using Resolvanta.Web.Persistence;

namespace Resolvanta.Web.Identity;

internal static class AccountAdministration
{
    internal static async Task<IResult> AddCompanyAsync(CompanyRequest request, ResolvantaDbContext db,
        TimeProvider clock, CancellationToken cancellationToken)
    {
        var name = request.Name?.Trim();
        if (name is not { Length: > 0 and <= 200 })
            return Results.BadRequest();

        var company = new ClientCompany { Name = name, CreatedAt = clock.GetUtcNow() };
        db.ClientCompanies.Add(company);
        await db.SaveChangesAsync(cancellationToken);
        return Results.Json(new { company.Id, company.Name }, statusCode: StatusCodes.Status201Created);
    }

    internal static async Task<IResult> InviteAsync(InviteRequest request, ClaimsPrincipal principal,
        UserManager<ApplicationUser> users, ResolvantaDbContext db, IAccountMailer mailer, TimeProvider clock,
        CancellationToken cancellationToken)
    {
        var name = request.Name?.Trim();
        var roles = ValidRoles(request.Roles, request.ClientCompanyId);
        if (name is not { Length: > 0 and <= 200 } || !AccountEndpoints.IsEmail(request.Email) ||
            roles is null || !Guid.TryParse(users.GetUserId(principal), out var invitedBy))
            return Results.BadRequest();

        if (request.ClientCompanyId is Guid companyId &&
            !await db.ClientCompanies.AnyAsync(company => company.Id == companyId && company.IsActive, cancellationToken))
            return Results.BadRequest();

        var email = request.Email!.Trim();
        var user = new ApplicationUser
        {
            Email = email,
            UserName = email,
            Name = name,
            ClientCompanyId = request.ClientCompanyId,
            InvitedById = invitedBy
        };

        try
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            var result = await users.CreateAsync(user);
            if (!result.Succeeded)
                return AccountEndpoints.IdentityError(result);

            result = await users.AddToRolesAsync(user, roles!);
            if (!result.Succeeded)
                return AccountEndpoints.IdentityError(result);

            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return Results.Conflict();
        }

        var invitationSent = await SendActivationAsync(user, users, mailer, clock, cancellationToken);
        return Results.Json(new { user.Id, InvitationSent = invitationSent }, statusCode: StatusCodes.Status201Created);
    }

    internal static async Task<IResult> ResendAsync(Guid id, UserManager<ApplicationUser> users,
        ResolvantaDbContext db, IAccountMailer mailer, TimeProvider clock, CancellationToken cancellationToken)
    {
        if (id == IncidentAiProposal.ServiceUserId)
            return Results.NotFound();
        var user = await users.FindByIdAsync(id.ToString());
        if (user is null)
            return Results.NotFound();
        if (user.Status != AccountStatus.PendingActivation || (user.ClientCompanyId is Guid company &&
            !await db.ClientCompanies.AnyAsync(item => item.Id == company && item.IsActive, cancellationToken)))
            return Results.Conflict();

        return await SendActivationAsync(user, users, mailer, clock, cancellationToken)
            ? Results.NoContent()
            : Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
    }

    internal static async Task<IResult> DisableAsync(Guid id, UserManager<ApplicationUser> users,
        ResolvantaDbContext db, CancellationToken cancellationToken)
    {
        try
        {
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
            var user = await users.FindByIdAsync(id.ToString());
            if (user is null || id == IncidentAiProposal.ServiceUserId)
                return Results.NotFound();
            if (user.Status == AccountStatus.Disabled)
                return Results.NoContent();

            if (!await CanRemoveAdministratorAsync(user, users))
                return Results.Conflict();

            user.Status = AccountStatus.Disabled;
            var result = await users.UpdateSecurityStampAsync(user);
            if (!result.Succeeded)
                return AccountEndpoints.IdentityError(result);

            await transaction.CommitAsync(cancellationToken);
            return Results.NoContent();
        }
        catch (Exception exception) when (IsConcurrencyFailure(exception))
        {
            return Results.Conflict();
        }
    }

    internal static string[]? ValidRoles(string[]? requested, Guid? companyId)
    {
        var roles = requested?.Distinct(StringComparer.Ordinal).ToArray();
        if (roles is not { Length: > 0 and <= 4 } ||
            roles.Any(role => !AccountRoles.All.Contains(role, StringComparer.Ordinal)))
            return null;

        var client = roles.Contains(AccountRoles.Client, StringComparer.Ordinal);
        return client == companyId.HasValue && (!client || roles.Length == 1) ? roles : null;
    }

    internal static async Task<bool> CanRemoveAdministratorAsync(ApplicationUser user, UserManager<ApplicationUser> users)
    {
        if (user.Status != AccountStatus.Active || !await users.IsInRoleAsync(user, AccountRoles.Administrator))
            return true;
        var administrators = await users.GetUsersInRoleAsync(AccountRoles.Administrator);
        return administrators.Any(other => other.Id != user.Id && other.Status == AccountStatus.Active &&
            other.EmailConfirmed && other.ClientCompanyId == null);
    }

    internal static bool IsConcurrencyFailure(Exception exception) => exception is DbUpdateConcurrencyException ||
        exception is PostgresException { SqlState: PostgresErrorCodes.SerializationFailure } ||
        exception is DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.SerializationFailure } };

    internal static async Task<bool> SendActivationAsync(ApplicationUser user, UserManager<ApplicationUser> users,
        IAccountMailer mailer, TimeProvider clock, CancellationToken cancellationToken)
    {
        var token = await users.GenerateUserTokenAsync(user, AccountTokens.ActivationProvider, AccountTokens.ActivationPurpose);
        if (!await mailer.SendAsync(user, "/activar", token, cancellationToken))
            return false;

        user.InvitationSentAt = clock.GetUtcNow();
        await users.UpdateAsync(user);
        return true;
    }

    internal sealed record CompanyRequest(string? Name);
    internal sealed record InviteRequest(string? Name, string? Email, Guid? ClientCompanyId, string[]? Roles);
}
