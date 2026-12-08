using Microsoft.EntityFrameworkCore;
using Resolvanta.Web.Persistence;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddHealthChecks();

var connectionString = builder.Configuration.GetConnectionString("Resolvanta");
if (!string.IsNullOrWhiteSpace(connectionString))
{
    builder.Services.AddDbContext<ResolvantaDbContext>(options => options.UseNpgsql(connectionString));
}

var app = builder.Build();

app.UseDefaultFiles();
app.UseStaticFiles();

app.MapHealthChecks("/healthz");
app.MapFallback("/api/{**path}", () => Results.NotFound());
app.MapFallbackToFile("index.html");

app.Run();
