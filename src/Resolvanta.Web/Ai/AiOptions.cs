using System.Globalization;
using System.Threading.RateLimiting;

namespace Resolvanta.Web.Ai;

internal sealed class AiOptions
{
    public string Provider { get; private init; } = "Disabled";
    public string? Model { get; private init; }
    public bool AutoReplyEnabled { get; private init; }
    public string? ApiKey { get; private init; }
    public string? DevelopmentEndpoint { get; private init; }
    public int MaxOutputTokens { get; private init; }
    public int TimeoutSeconds { get; private init; }
    public int RequestsPerMinute { get; private init; }

    public bool CanUseOpenAi =>
        string.Equals(Provider, "OpenAI", StringComparison.OrdinalIgnoreCase) &&
        !string.IsNullOrWhiteSpace(Model) && Model.Length <= 200 && !string.IsNullOrWhiteSpace(ApiKey) &&
        !ApiKey.Any(character => char.IsWhiteSpace(character) || char.IsControl(character)) &&
        MaxOutputTokens is >= 128 and <= 2000 &&
        TimeoutSeconds is >= 1 and <= 60 &&
        RequestsPerMinute is >= 1 and <= 60;

    public static AiOptions Read(IConfiguration section) => new()
    {
        Provider = section["Provider"] ?? "Disabled",
        Model = section["Model"],
        AutoReplyEnabled = bool.TryParse(section["AutoReplyEnabled"], out var enabled) && enabled,
        ApiKey = section["ApiKey"],
        DevelopmentEndpoint = section["DevelopmentEndpoint"],
        MaxOutputTokens = ReadLimit(section["MaxOutputTokens"], 500),
        TimeoutSeconds = ReadLimit(section["TimeoutSeconds"], 15),
        RequestsPerMinute = ReadLimit(section["RequestsPerMinute"], 6)
    };

    private static int ReadLimit(string? value, int fallback) =>
        string.IsNullOrWhiteSpace(value) ? fallback : int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var limit) ? limit : 0;
}

internal sealed class AiCallBudget(AiOptions options) : IDisposable
{
    private readonly FixedWindowRateLimiter limiter = new(new FixedWindowRateLimiterOptions
    {
        PermitLimit = Math.Clamp(options.RequestsPerMinute, 1, 60),
        Window = TimeSpan.FromMinutes(1),
        QueueLimit = 0
    });

    public RateLimitLease Acquire() => limiter.AttemptAcquire();
    public void Dispose() => limiter.Dispose();
}
