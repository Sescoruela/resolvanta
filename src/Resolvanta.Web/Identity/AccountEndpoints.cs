using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Resolvanta.Web.Incidents;
using Resolvanta.Web.Persistence;

namespace Resolvanta.Web.Identity;

internal static class AccountEndpoints
{
    public static void MapAccountEndpoints(this WebApplication app)
    {
        var api = app.MapGroup("/api")
            .AddEndpointFilter(IdentityModule.ValidateCsrfAsync);
        var auth = api.MapGroup("/auth");
        var publicActions = auth.MapGroup("")
            .RequireRateLimiting(IdentityModule.AccountTraffic);

        auth.MapGet("/csrf", IssueCsrf);
        publicActions.MapPost("/login", LoginAsync);
        publicActions.MapPost("/activar", ActivateAsync);
        publicActions.MapPost("/recuperar", RequestResetAsync);
        publicActions.MapPost("/restablecer", ResetAsync);
        auth.MapGet("/session", SessionAsync).RequireAuthorization();
        auth.MapPost("/logout", LogoutAsync).RequireAuthorization();
        api.MapGet("/clientes/{id:guid}", CompanyAsync).RequireAuthorization();

        var admin = api.MapGroup("/admin")
            .RequireAuthorization(policy => policy.RequireRole(AccountRoles.Administrator));
        admin.AddEndpointFilter(async (context, next) =>
        {
            var http = context.HttpContext;
            http.Response.Headers.CacheControl = "no-store";
            var users = http.RequestServices.GetRequiredService<UserManager<ApplicationUser>>();
            return await users.GetUserAsync(http.User) is { ClientCompanyId: null }
                ? await next(context) : Results.Forbid();
        });
        admin.MapDirectory();
        admin.MapCategoryAdministration();
        admin.MapPost("/clientes", AccountAdministration.AddCompanyAsync);
        admin.MapPost("/usuarios", AccountAdministration.InviteAsync);
        admin.MapPost("/usuarios/{id:guid}/reenviar", AccountAdministration.ResendAsync)
            .RequireRateLimiting(IdentityModule.AccountTraffic);
        admin.MapPost("/usuarios/{id:guid}/desactivar", AccountAdministration.DisableAsync);
    }

    private static IResult IssueCsrf(HttpContext http, IAntiforgery antiforgery, IWebHostEnvironment environment)
    {
        var token = antiforgery.GetAndStoreTokens(http).RequestToken!;
        http.Response.Cookies.Append("XSRF-TOKEN", token, new CookieOptions
        {
            Path = "/",
            SameSite = SameSiteMode.Lax,
            Secure = !environment.IsDevelopment() || http.Request.IsHttps,
            HttpOnly = false,
            IsEssential = true
        });
        http.Response.Headers.CacheControl = "no-store";
        return Results.NoContent();
    }

    private static async Task<IResult> LoginAsync(LoginRequest request, UserManager<ApplicationUser> users,
        SignInManager<ApplicationUser> signIn, ResolvantaDbContext db)
    {
        var user = IsEmail(request.Email) ? await users.FindByEmailAsync(request.Email!.Trim()) : null;
        if (user is null || string.IsNullOrEmpty(request.Password) ||
            !await IdentityModule.CanSignInAsync(user, db))
            return Results.Unauthorized();

        var result = await signIn.CheckPasswordSignInAsync(user, request.Password, lockoutOnFailure: true);
        if (!result.Succeeded)
            return Results.Unauthorized();

        await signIn.SignInAsync(user, isPersistent: false);
        return Results.NoContent();
    }

    private static async Task<IResult> SessionAsync(
        HttpContext http, ClaimsPrincipal principal, UserManager<ApplicationUser> users)
    {
        var user = await users.GetUserAsync(principal);
        if (user is null)
            return Results.Unauthorized();

        http.Response.Headers.CacheControl = "no-store";
        return Results.Ok(new { user.Id, user.Name, user.Email, user.ClientCompanyId, Roles = await users.GetRolesAsync(user) });
    }

    private static async Task<IResult> CompanyAsync(Guid id, HttpContext http, ClaimsPrincipal principal,
        UserManager<ApplicationUser> users, ResolvantaDbContext db, CancellationToken cancellationToken)
    {
        http.Response.Headers.CacheControl = "no-store";
        var user = await users.GetUserAsync(principal);
        if (user is null)
            return Results.Unauthorized();

        var companies = db.ClientCompanies.AsNoTracking().Where(company => company.Id == id);
        if (user.ClientCompanyId is Guid companyId && principal.IsInRole(AccountRoles.Client))
            companies = companies.Where(company => company.Id == companyId && company.IsActive);
        else if (user.ClientCompanyId is not null ||
            (!principal.IsInRole(AccountRoles.Technician) && !principal.IsInRole(AccountRoles.Administrator)))
            return Results.NotFound();

        var company = await companies.Select(company => new { company.Id, company.Name })
            .SingleOrDefaultAsync(cancellationToken);
        return company is null ? Results.NotFound() : Results.Ok(company);
    }

    private static async Task<IResult> LogoutAsync(SignInManager<ApplicationUser> signIn)
    {
        await signIn.SignOutAsync();
        return Results.NoContent();
    }

    private static async Task<IResult> ActivateAsync(TokenRequest request, UserManager<ApplicationUser> users,
        ResolvantaDbContext db, TimeProvider clock)
    {
        var token = AccountTokens.DecodeFromLink(request.Token);
        if (request.Id == Guid.Empty || token is null || request.Password is not { Length: > 0 and <= 1024 })
            return InvalidLink();

        var user = await users.FindByIdAsync(request.Id.ToString());
        if (user is null || user.Status != AccountStatus.PendingActivation ||
            (user.ClientCompanyId is not null &&
                !await db.ClientCompanies.AnyAsync(company => company.Id == user.ClientCompanyId && company.IsActive)) ||
            !await users.VerifyUserTokenAsync(user, AccountTokens.ActivationProvider,
                AccountTokens.ActivationPurpose, token))
            return InvalidLink();

        user.EmailConfirmed = true;
        user.Status = AccountStatus.Active;
        user.ActivatedAt = clock.GetUtcNow();
        var result = await users.AddPasswordAsync(user, request.Password);
        return result.Succeeded ? Results.NoContent() : IdentityError(result);
    }

    private static IResult RequestResetAsync(EmailRequest request, AccountRecovery recovery)
    {
        if (IsEmail(request.Email))
            recovery.Request(request.Email!.Trim());
        return Results.Accepted();
    }

    private static async Task<IResult> ResetAsync(TokenRequest request, UserManager<ApplicationUser> users,
        ResolvantaDbContext db)
    {
        var token = AccountTokens.DecodeFromLink(request.Token);
        if (request.Id == Guid.Empty || token is null || request.Password is not { Length: > 0 and <= 1024 })
            return InvalidLink();

        var user = await users.FindByIdAsync(request.Id.ToString());
        if (user is null || !await IdentityModule.CanSignInAsync(user, db))
            return InvalidLink();

        var result = await users.ResetPasswordAsync(user, token, request.Password);
        return result.Succeeded ? Results.NoContent() : IdentityError(result);
    }

    internal static bool IsEmail(string? email) =>
        email is { Length: > 0 and <= 256 } && new EmailAddressAttribute().IsValid(email.Trim());

    internal static IResult IdentityError(IdentityResult result) =>
        result.Errors.Any(error => error.Code == "ConcurrencyFailure")
            ? Results.Conflict()
            : Results.BadRequest(new { errors = result.Errors.Select(error => error.Code) });

    private static IResult InvalidLink() => Results.BadRequest(new { errors = new[] { "InvalidToken" } });

    internal sealed record LoginRequest(string? Email, string? Password);
    internal sealed record EmailRequest(string? Email);
    internal sealed record TokenRequest(Guid Id, string? Token, string? Password);
}
