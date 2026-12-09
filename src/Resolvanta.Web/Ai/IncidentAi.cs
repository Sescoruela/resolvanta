using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Resolvanta.Web.Identity;
using Resolvanta.Web.Incidents;
using Resolvanta.Web.Persistence;

namespace Resolvanta.Web.Ai;

internal static class IncidentAi
{
    public static void AddIncidentAi(this WebApplicationBuilder builder)
    {
        builder.Services.AddSingleton(AiOptions.Read(builder.Configuration.GetSection("Ai")));
        builder.Services.AddSingleton<AiCallBudget>();
        builder.Services.AddScoped<AiSourceContext>();
        builder.Services.AddScoped<AiProposalProcessor>();
        builder.Services.AddHostedService<AiProposalWorker>();
        builder.Services.AddHttpClient<IIncidentAiProvider, OpenAiIncidentProvider>(client =>
            {
                client.Timeout = Timeout.InfiniteTimeSpan;
                client.MaxResponseContentBufferSize = 256 * 1024;
            })
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
            .RemoveAllLoggers();
    }

    public static void MapIncidentAi(this RouteGroupBuilder group)
    {
        group.MapPost("/{id:guid}/ia/comprobar-fuentes", CheckAsync)
            .RequireAuthorization(policy => policy.RequireRole(AccountRoles.Technician));
        group.MapProposals();
        group.MapAiEvaluation();
    }

    private static async Task<IResult> CheckAsync(Guid id, HttpContext http, ClaimsPrincipal principal,
        UserManager<ApplicationUser> users, AiSourceContext sources, ResolvantaDbContext db,
        IIncidentAiProvider provider, CancellationToken cancellationToken)
    {
        http.Response.Headers.CacheControl = "no-store";
        if (await IncidentConversation.ResolveAsync(principal, users) is not { } actor)
            return Results.Unauthorized();
        if (!actor.Access.Technician)
            return Results.Forbid();

        var incident = await db.Incidents.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (incident is null)
            return Results.NotFound();
        if (!provider.IsAvailable)
            return Failure("providerUnavailable", StatusCodes.Status503ServiceUnavailable);

        var context = await sources.PrepareAsync(incident, cancellationToken);
        if (context is null)
            return Failure("recipientUnavailable", StatusCodes.Status409Conflict);
        if (context.Sources.Length == 0)
            return Results.Ok(new { status = "noSources", sources = Array.Empty<SourceReference>() });

        var result = await provider.CheckSourcesAsync(context.Input, cancellationToken);
        return result.Outcome switch
        {
            AiOutcome.Completed => Results.Ok(new
            {
                status = "completed", result.Text, result.Usage,
                sources = context.Sources
            }),
            AiOutcome.RateLimited => Failure("rateLimited", StatusCodes.Status429TooManyRequests),
            AiOutcome.TimedOut => Failure("providerTimeout", StatusCodes.Status504GatewayTimeout),
            _ => Failure("providerUnavailable", StatusCodes.Status503ServiceUnavailable)
        };
    }

    private static IResult Failure(string status, int code) => Results.Json(new { status }, statusCode: code);

}
