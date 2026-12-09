using System.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Resolvanta.Web.Persistence;

namespace Resolvanta.Web.Identity;

internal static class BootstrapAdmin
{
    public static async Task<int> RunAsync(IServiceProvider services, string email, bool allowExisting = false)
    {
        if (!AccountEndpoints.IsEmail(email))
        {
            Console.Error.WriteLine("Indica un correo válido para el administrador.");
            return 1;
        }

        var password = Environment.GetEnvironmentVariable("RESOLVANTA_BOOTSTRAP_PASSWORD");
        if (!allowExisting && string.IsNullOrEmpty(password))
            return MissingPassword();

        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ResolvantaDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var clock = scope.ServiceProvider.GetRequiredService<TimeProvider>();
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        var administrators = await users.GetUsersInRoleAsync(AccountRoles.Administrator);
        if (administrators.Count != 0)
        {
            if (allowExisting)
                return 0;

            Console.Error.WriteLine("Ya existe una cuenta con el rol administrador.");
            return 1;
        }

        if (string.IsNullOrEmpty(password))
            return MissingPassword();

        var user = new ApplicationUser
        {
            Name = "Administrador",
            Email = email.Trim(),
            UserName = email.Trim(),
            EmailConfirmed = true,
            Status = AccountStatus.Active,
            ActivatedAt = clock.GetUtcNow()
        };
        var result = await users.CreateAsync(user, password);
        if (result.Succeeded)
            result = await users.AddToRoleAsync(user, AccountRoles.Administrator);

        if (!result.Succeeded)
        {
            Console.Error.WriteLine(string.Join(", ", result.Errors.Select(error => error.Code)));
            return 1;
        }

        await transaction.CommitAsync();
        Console.WriteLine("Administrador inicial creado.");
        return 0;
    }

    private static int MissingPassword()
    {
        Console.Error.WriteLine("Proporciona la contraseña inicial mediante RESOLVANTA_BOOTSTRAP_PASSWORD.");
        return 1;
    }
}
