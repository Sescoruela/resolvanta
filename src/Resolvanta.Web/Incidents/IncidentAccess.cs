using System.Security.Claims;
using Resolvanta.Web.Identity;

namespace Resolvanta.Web.Incidents;

internal sealed record IncidentAccess(Guid UserId, Guid? CompanyId, bool Customer, bool Employee,
    bool Technician, bool Administrator)
{
    public static IncidentAccess Resolve(ClaimsPrincipal principal, ApplicationUser user)
    {
        var internalAccount = user.ClientCompanyId is null;
        return new(user.Id, user.ClientCompanyId,
            !internalAccount && principal.IsInRole(AccountRoles.Client),
            internalAccount && principal.IsInRole(AccountRoles.Employee),
            internalAccount && principal.IsInRole(AccountRoles.Technician),
            internalAccount && principal.IsInRole(AccountRoles.Administrator));
    }

    public bool CanOpen => Customer || Employee || Technician;

    public IQueryable<Incident> WithContent(IQueryable<Incident> incidents)
    {
        if (Technician)
            return incidents;

        var companyId = CompanyId;
        var userId = UserId;
        var customer = Customer;
        var employee = Employee;
        return incidents.Where(incident => (customer && incident.ClientCompanyId == companyId) ||
            (employee && incident.ClientCompanyId == null && incident.RequesterId == userId));
    }
}
