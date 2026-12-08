using System.Threading.Channels;
using Microsoft.AspNetCore.Identity;
using Resolvanta.Web.Persistence;

namespace Resolvanta.Web.Identity;

internal sealed class AccountRecovery(IServiceScopeFactory scopeFactory, ILogger<AccountRecovery> logger)
    : BackgroundService
{
    private readonly Channel<string> requests = Channel.CreateBounded<string>(new BoundedChannelOptions(100)
    {
        SingleReader = true,
        FullMode = BoundedChannelFullMode.DropWrite
    });

    public void Request(string email) => requests.Writer.TryWrite(email);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var email in requests.Reader.ReadAllAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
                var db = scope.ServiceProvider.GetRequiredService<ResolvantaDbContext>();
                var user = await users.FindByEmailAsync(email);
                if (user is null || !await IdentityModule.CanSignInAsync(user, db))
                    continue;

                var token = await users.GeneratePasswordResetTokenAsync(user);
                var mailer = scope.ServiceProvider.GetRequiredService<IAccountMailer>();
                await mailer.SendAsync(user, "/restablecer", token, stoppingToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogWarning("Account recovery request could not be processed ({FailureType}).", exception.GetType().Name);
            }
        }
    }
}
