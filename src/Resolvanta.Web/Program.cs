using Microsoft.EntityFrameworkCore;
using Resolvanta.Web;
using Resolvanta.Web.Ai;
using Resolvanta.Web.Identity;
using Resolvanta.Web.Incidents;
using Resolvanta.Web.Knowledge;
using Resolvanta.Web.Persistence;

var bootstrap = args is ["bootstrap-admin", _];
var migrate = args is ["migrate"];
var maintenance = bootstrap || migrate;
var builder = WebApplication.CreateBuilder(maintenance ? [] : args);
builder.Services.AddHealthChecks();

var render = builder.Configuration.GetValue<bool>("Deployment:Render");
if (render && !maintenance)
    RenderDeployment.ConfigureWeb(builder);

var connectionString = render
    ? RenderDeployment.DatabaseConnection(builder.Configuration)
    : builder.Configuration.GetConnectionString("Resolvanta");
var identityEnabled = !string.IsNullOrWhiteSpace(connectionString);
if (identityEnabled)
{
    builder.AddAccountAccess(connectionString!);
    builder.AddIncidentAi();
    builder.Services.AddSingleton<IncidentAttachmentStorage>();
}

var app = builder.Build();
if (maintenance)
{
    if (!identityEnabled)
    {
        Console.Error.WriteLine("Configura la conexión a PostgreSQL antes de ejecutar el comando.");
        return 1;
    }

    if (bootstrap)
        return await BootstrapAdmin.RunAsync(app.Services, args[1]);

    await using var scope = app.Services.CreateAsyncScope();
    var database = scope.ServiceProvider.GetRequiredService<ResolvantaDbContext>();
    await database.Database.MigrateAsync();
    return 0;
}

if (render)
    app.UseForwardedHeaders();
app.UseDefaultFiles();
app.UseStaticFiles();

if (identityEnabled)
{
    _ = app.Services.GetRequiredService<IncidentAttachmentStorage>();
    app.UseAuthentication();
    app.UseAuthorization();
    app.UseRateLimiter();
    app.MapAccountEndpoints();
    app.MapIncidentEndpoints();
    app.MapArticleEndpoints();
}

app.MapHealthChecks("/healthz");
app.MapFallback("/api/{**path}", () => Results.NotFound());
app.MapFallbackToFile("index.html");

await app.RunAsync();
return 0;
