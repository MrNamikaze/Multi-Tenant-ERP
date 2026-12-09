using Erp.Domain.Modules.Tenancy;
using Erp.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Erp.Web.Tenancy;

internal static class CompanyCommand
{
    public static async Task RunAsync(IServiceProvider services, string[] args)
    {
        var create = args[0] == "company-create";
        if (args.Length != (create ? 4 : 3))
            throw new ArgumentException("Usage: company-create SLUG NAME OWNER_EMAIL or company-add-member SLUG EMAIL");

        var db = services.GetRequiredService<ErpDbContext>();
        var user = await services.GetRequiredService<UserManager<IdentityUser>>().FindByEmailAsync(args[^1])
            ?? throw new InvalidOperationException("Register the account first.");
        Tenant tenant;
        if (create)
        {
            tenant = new Tenant(args[1], args[2]);
            db.Tenants.Add(tenant);
        }
        else
        {
            tenant = await db.Tenants.SingleOrDefaultAsync(x => x.Slug == args[1] && x.Status == "active")
                ?? throw new InvalidOperationException("Active company not found.");
            var existing = await db.TenantMemberships.FindAsync(tenant.Id, user.Id);
            if (existing?.IsActive == true) return;
            if (existing is not null) throw new InvalidOperationException("Membership has been deactivated.");
        }

        db.TenantMemberships.Add(new TenantMembership(tenant.Id, user.Id, isOwner: create));
        await db.SaveChangesAsync();
    }
}
