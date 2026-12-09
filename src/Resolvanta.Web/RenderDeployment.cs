using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Npgsql;
using Resolvanta.Web.Identity;
using Resolvanta.Web.Persistence;

namespace Resolvanta.Web;

internal static class RenderDeployment
{
    internal static string DatabaseConnection(IConfiguration configuration)
    {
        var database = configuration.GetSection("RenderDatabase");
        return new NpgsqlConnectionStringBuilder
        {
            Host = Required(database, "Host"),
            Port = database.GetValue("Port", 5432),
            Database = Required(database, "Name"),
            Username = Required(database, "User"),
            Password = Required(database, "Password"),
            SslMode = SslMode.Require,
            GssEncryptionMode = GssEncryptionMode.Disable,
        }.ConnectionString;
    }

    internal static void ConfigureWeb(WebApplicationBuilder builder, bool requireSmtp)
    {
        var configuration = builder.Configuration;
        configuration["Access:PublicUrl"] ??= configuration["RENDER_EXTERNAL_URL"];
        if (!Uri.TryCreate(configuration["Access:PublicUrl"], UriKind.Absolute, out var origin) ||
            origin.Scheme != Uri.UriSchemeHttps || origin.AbsolutePath != "/" ||
            origin.UserInfo.Length != 0 || origin.Query.Length != 0 || origin.Fragment.Length != 0)
        {
            throw new InvalidOperationException("Configura el origen HTTPS de la demo mediante Access__PublicUrl o RENDER_EXTERNAL_URL.");
        }

        Required(configuration.GetSection("Access"), "KeysPath");
        Required(configuration.GetSection("IncidentAttachments"), "Directory");
        if (requireSmtp || !string.IsNullOrWhiteSpace(configuration["Smtp:Host"]))
        {
            Required(configuration.GetSection("Smtp"), "Host");
            Required(configuration.GetSection("Smtp"), "From");
        }

        builder.Services.Configure<ForwardedHeadersOptions>(options =>
        {
            // Render termina TLS en su proxy. Solo se consume el esquema del último salto.
            options.ForwardedHeaders = ForwardedHeaders.XForwardedProto;
            options.ForwardLimit = 1;
            options.KnownIPNetworks.Clear();
            options.KnownProxies.Clear();
        });
        builder.Services.AddHealthChecks().AddCheck<RenderDatabaseHealthCheck>("postgresql");
    }

    internal static async Task MigrateAsync(IServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<ResolvantaDbContext>();
        await database.Database.MigrateAsync();
    }

    internal static async Task<int> PrepareFreeDemoAsync(IServiceProvider services, IConfiguration configuration)
    {
        var email = Required(configuration.GetSection("Deployment"), "DemoAdminEmail");
        await MigrateAsync(services);
        return await BootstrapAdmin.RunAsync(services, email, allowExisting: true);
    }

    private static string Required(IConfigurationSection section, string key) =>
        section[key] is { } value && !string.IsNullOrWhiteSpace(value)
            ? value
            : throw new InvalidOperationException($"Falta la configuración {section.Path}:{key}.");
}

internal sealed class RenderDatabaseHealthCheck(ResolvantaDbContext database) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context,
        CancellationToken cancellationToken = default) =>
        await database.Database.CanConnectAsync(cancellationToken)
            ? HealthCheckResult.Healthy()
            : HealthCheckResult.Unhealthy("PostgreSQL no está disponible.");
}
