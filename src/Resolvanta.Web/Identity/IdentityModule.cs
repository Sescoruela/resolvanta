using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Resolvanta.Web.Persistence;

namespace Resolvanta.Web.Identity;

internal static class IdentityModule
{
    internal const string AccountTraffic = "AccountTraffic";

    public static void AddAccountAccess(this WebApplicationBuilder builder, string connectionString)
    {
        var services = builder.Services;
        var configuredHistorySchema = builder.Configuration["Persistence:MigrationsHistorySchema"];
        var historySchema = string.IsNullOrWhiteSpace(configuredHistorySchema) ? "public" : configuredHistorySchema.Trim();
        services.AddDbContext<ResolvantaDbContext>(options => options.UseNpgsql(connectionString,
            provider => provider.MigrationsHistoryTable("__EFMigrationsHistory", historySchema)));
        services.AddOptions<AccessOptions>()
            .Bind(builder.Configuration.GetSection(AccessOptions.Section))
            .Validate(options => options.ActivationLifetime > TimeSpan.Zero &&
                options.ResetLifetime > TimeSpan.Zero && options.SessionLifetime > TimeSpan.Zero,
                "Account lifetimes must be positive.");
        services.Configure<AccountMailOptions>(builder.Configuration.GetSection("Smtp"));
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<IAccountMailer, AccountMailer>();
        services.AddSingleton<AccountRecovery>();
        services.AddHostedService(services => services.GetRequiredService<AccountRecovery>());

        var keysPath = builder.Configuration["Access:KeysPath"];
        var protection = services.AddDataProtection().SetApplicationName("Resolvanta");
        if (!string.IsNullOrWhiteSpace(keysPath))
            protection.PersistKeysToFileSystem(new DirectoryInfo(keysPath));

        services.AddIdentity<ApplicationUser, IdentityRole<Guid>>(options =>
        {
            options.User.RequireUniqueEmail = true;
            options.SignIn.RequireConfirmedEmail = true;
            options.Password.RequiredLength = 12;
            options.Lockout.MaxFailedAccessAttempts = 5;
            options.Tokens.PasswordResetTokenProvider = AccountTokens.ResetProvider;
        })
        .AddEntityFrameworkStores<ResolvantaDbContext>()
        .AddTokenProvider<ActivationTokenProvider>(AccountTokens.ActivationProvider)
        .AddTokenProvider<ResetTokenProvider>(AccountTokens.ResetProvider);
        services.AddAuthorization();

        var securePolicy = builder.Environment.IsDevelopment()
            ? CookieSecurePolicy.SameAsRequest
            : CookieSecurePolicy.Always;
        services.AddOptions<Microsoft.AspNetCore.Authentication.Cookies.CookieAuthenticationOptions>(
                IdentityConstants.ApplicationScheme)
            .Configure<IOptions<AccessOptions>>((options, access) =>
            {
                options.Cookie.Name = "Resolvanta.Session";
                options.Cookie.Path = "/api";
                options.Cookie.HttpOnly = true;
                options.Cookie.SameSite = SameSiteMode.Lax;
                options.Cookie.SecurePolicy = securePolicy;
                options.ExpireTimeSpan = access.Value.SessionLifetime;
                options.SlidingExpiration = false;
                options.Events.OnRedirectToLogin = context =>
                {
                    context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                    return Task.CompletedTask;
                };
                options.Events.OnRedirectToAccessDenied = context =>
                {
                    context.Response.StatusCode = StatusCodes.Status403Forbidden;
                    return Task.CompletedTask;
                };
                options.Events.OnValidatePrincipal = async context =>
                {
                    var signIn = context.HttpContext.RequestServices.GetRequiredService<SignInManager<ApplicationUser>>();
                    var user = await signIn.ValidateSecurityStampAsync(context.Principal);
                    if (user is not null && await CanSignInAsync(user, context.HttpContext.RequestServices.GetRequiredService<ResolvantaDbContext>()))
                        return;

                    context.RejectPrincipal();
                    await signIn.SignOutAsync();
                };
            });

        services.AddAntiforgery(options =>
        {
            options.HeaderName = "X-XSRF-TOKEN";
            options.Cookie.Name = "Resolvanta.Antiforgery";
            options.Cookie.SecurePolicy = securePolicy;
        });
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.AddPolicy(AccountTraffic, context => RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 30, Window = TimeSpan.FromMinutes(1), QueueLimit = 0
                }));
        });
    }

    public static async Task<bool> CanSignInAsync(
        ApplicationUser user, ResolvantaDbContext db)
    {
        if (user.Status != AccountStatus.Active || !user.EmailConfirmed)
            return false;
        if (user.ClientCompanyId is null)
            return true;

        return await db.ClientCompanies.AnyAsync(company => company.Id == user.ClientCompanyId && company.IsActive);
    }

    public static async ValueTask<object?> ValidateCsrfAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        if (HttpMethods.IsPost(context.HttpContext.Request.Method))
        {
            var antiforgery = context.HttpContext.RequestServices.GetRequiredService<IAntiforgery>();
            try
            {
                await antiforgery.ValidateRequestAsync(context.HttpContext);
            }
            catch (AntiforgeryValidationException)
            {
                return Results.BadRequest();
            }
        }

        return await next(context);
    }
}
