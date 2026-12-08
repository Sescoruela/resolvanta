using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;

namespace Resolvanta.Web.Identity;

internal sealed class AccessOptions
{
    public static readonly string Section = "Access";
    public TimeSpan ActivationLifetime { get; set; } = TimeSpan.FromHours(24);
    public TimeSpan ResetLifetime { get; set; } = TimeSpan.FromHours(1);
    public TimeSpan SessionLifetime { get; set; } = TimeSpan.FromHours(8);
    public string? PublicUrl { get; set; }
    public string? KeysPath { get; set; }
}

internal static class AccountTokens
{
    public const string ActivationProvider = "AccountActivation";
    public const string ActivationPurpose = "ActivateAccount";
    public const string ResetProvider = "AccountPasswordReset";

    public static string EncodeForLink(string token) => WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));

    public static string? DecodeFromLink(string? token)
    {
        if (token is not { Length: > 0 and <= 4096 })
            return null;

        try
        {
            return Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(token));
        }
        catch (FormatException)
        {
            return null;
        }
    }
}

internal sealed class ActivationTokenProvider(
    IDataProtectionProvider protection, IOptions<AccessOptions> options,
    ILogger<DataProtectorTokenProvider<ApplicationUser>> logger)
    : DataProtectorTokenProvider<ApplicationUser>(protection,
        Microsoft.Extensions.Options.Options.Create(new DataProtectionTokenProviderOptions
        {
            Name = AccountTokens.ActivationProvider,
            TokenLifespan = options.Value.ActivationLifetime
        }), logger);

internal sealed class ResetTokenProvider(
    IDataProtectionProvider protection, IOptions<AccessOptions> options,
    ILogger<DataProtectorTokenProvider<ApplicationUser>> logger)
    : DataProtectorTokenProvider<ApplicationUser>(protection,
        Microsoft.Extensions.Options.Options.Create(new DataProtectionTokenProviderOptions
        {
            Name = AccountTokens.ResetProvider,
            TokenLifespan = options.Value.ResetLifetime
        }), logger);
