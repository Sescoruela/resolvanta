using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Identity;

namespace Resolvanta.Web.Identity;

[JsonConverter(typeof(JsonStringEnumConverter<AccountStatus>))]
internal enum AccountStatus
{
    PendingActivation,
    Active,
    Disabled
}

internal sealed class ApplicationUser : IdentityUser<Guid>
{
    public string Name { get; set; } = "";
    public Guid? ClientCompanyId { get; set; }
    public ClientCompany? ClientCompany { get; set; }
    public AccountStatus Status { get; set; }
    public Guid? InvitedById { get; set; }
    public DateTimeOffset? InvitationSentAt { get; set; }
    public DateTimeOffset? ActivatedAt { get; set; }
}

internal sealed class ClientCompany
{
    public Guid Id { get; init; }
    public string Name { get; init; } = "";
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; init; }
}

internal static class AccountRoles
{
    public const string Administrator = "Administrator";
    public const string Technician = "Technician";
    public const string Employee = "Employee";
    public const string Client = "Client";

    public static readonly string[] All = [Administrator, Technician, Employee, Client];
}
