using Erp.Application.Tenancy;
using Erp.Infrastructure.Persistence;

namespace Erp.Infrastructure.Tenancy;

public sealed class CompanyDirectory(ErpDbContext db)
{
    public IQueryable<CompanyAccess> ForUser(string userId) =>
        from membership in db.TenantMemberships
        join tenant in db.Tenants on membership.TenantId equals tenant.Id
        where membership.UserId == userId && membership.IsActive && tenant.Status == "active"
        select new CompanyAccess
        {
            Id = tenant.Id, Name = tenant.Name, Slug = tenant.Slug, IsOwner = membership.IsOwner,
            RoleId = membership.RoleId
        };
}
