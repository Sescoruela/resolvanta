using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;

namespace Resolvanta.Web.Identity;

internal sealed class AccountMailOptions
{
    public string? Host { get; set; }
    public int Port { get; set; } = 587;
    public string? From { get; set; }
    public string? Username { get; set; }
    public string? Password { get; set; }
    public SecureSocketOptions Security { get; set; } = SecureSocketOptions.StartTls;
}

internal interface IAccountMailer
{
    Task<bool> SendAsync(ApplicationUser user, string path, string token, CancellationToken cancellationToken);
}

internal sealed class AccountMailer(
    IOptions<AccountMailOptions> settings, IOptions<AccessOptions> access,
    IWebHostEnvironment environment, ILogger<AccountMailer> logger) : IAccountMailer
{
    public async Task<bool> SendAsync(
        ApplicationUser user, string path, string token, CancellationToken cancellationToken)
    {
        var smtp = settings.Value;
        if (!TryGetOrigin(out var origin) || string.IsNullOrWhiteSpace(smtp.Host) ||
            !MailboxAddress.TryParse(smtp.From, out var from) ||
            !MailboxAddress.TryParse(user.Email, out var recipient) ||
            smtp.Port is < 1 or > 65535 ||
            (!environment.IsDevelopment() && smtp.Security is not
                (SecureSocketOptions.StartTls or SecureSocketOptions.SslOnConnect)))
        {
            logger.LogWarning("Account email delivery is unavailable because its configuration is incomplete.");
            return false;
        }

        // Fragments keep invitation and password reset tokens out of HTTP request URLs.
        var link = new Uri(origin, $"{path}#id={user.Id:D}&token={AccountTokens.EncodeForLink(token)}");
        var subject = path == "/activar" ? "Activa tu cuenta de Resolvanta" : "Restablece tu contraseña de Resolvanta";
        var message = new MimeMessage { Subject = subject };
        message.From.Add(from);
        message.To.Add(recipient);
        message.Body = new TextPart("plain") { Text = $"{subject}\n\n{link.AbsoluteUri}\n" };

        try
        {
            using var client = new SmtpClient { Timeout = 10_000 };
            await client.ConnectAsync(smtp.Host, smtp.Port, smtp.Security, cancellationToken);
            if (!string.IsNullOrWhiteSpace(smtp.Username))
                await client.AuthenticateAsync(smtp.Username, smtp.Password ?? "", cancellationToken);
            await client.SendAsync(message, cancellationToken);
            try
            {
                await client.DisconnectAsync(true, cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogDebug("SMTP disconnect failed after accepting the message ({FailureType}).", exception.GetType().Name);
            }
            return true;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning("Account email delivery failed ({FailureType}).", exception.GetType().Name);
            return false;
        }
    }

    private bool TryGetOrigin(out Uri origin)
    {
        if (Uri.TryCreate(access.Value.PublicUrl, UriKind.Absolute, out var parsed) &&
            (parsed.Scheme == "https" || (environment.IsDevelopment() && parsed.Scheme == "http" && parsed.IsLoopback)) &&
            parsed.AbsolutePath == "/" && parsed.UserInfo.Length == 0 &&
            parsed.Query.Length == 0 && parsed.Fragment.Length == 0)
        {
            origin = parsed;
            return true;
        }

        origin = null!;
        return false;
    }
}
