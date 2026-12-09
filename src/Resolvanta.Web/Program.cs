using Resolvanta.Web.Ai;
using Resolvanta.Web.Identity;
using Resolvanta.Web.Incidents;
using Resolvanta.Web.Knowledge;

var bootstrap = args is ["bootstrap-admin", _];
var builder = WebApplication.CreateBuilder(bootstrap ? [] : args);
builder.Services.AddHealthChecks();

var connectionString = builder.Configuration.GetConnectionString("Resolvanta");
var identityEnabled = !string.IsNullOrWhiteSpace(connectionString);
if (identityEnabled)
{
    builder.AddAccountAccess(connectionString!);
    builder.AddIncidentAi();
    builder.Services.AddSingleton<IncidentAttachmentStorage>();
}

var app = builder.Build();
if (bootstrap)
{
    if (!identityEnabled)
    {
        Console.Error.WriteLine("Configura la conexión a PostgreSQL antes de crear el administrador.");
        return 1;
    }

    return await BootstrapAdmin.RunAsync(app.Services, args[1]);
}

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
