using Erp.Domain.Modules.Tenancy;

namespace Erp.Application.Tenancy;

public sealed record CompanyAccess
{
    public required Guid Id { get; init; }
    public required string Name { get; init; }
    public required string Slug { get; init; }
    public required bool IsOwner { get; init; }
    public Guid? RoleId { get; init; }
}

public sealed class TenantContext
{
    public CompanyAccess? Company { get; private set; }
    private IReadOnlyCollection<string> permissions = [];

    public bool Allows(string permission) => Company is not null && (permissions.Contains(permission)
        || (permission == CompanyPermissions.MasterRead && permissions.Contains(CompanyPermissions.MasterManage))
        || (permission == CompanyPermissions.InventoryRead && permissions.Contains(CompanyPermissions.InventoryPost))
        || (permission == CompanyPermissions.PurchaseRead && permissions.Any(p => p is CompanyPermissions.PurchaseRequest
            or CompanyPermissions.PurchaseOrder or CompanyPermissions.PurchaseReceive))
        || (permission == CompanyPermissions.SalesRead && permissions.Any(p => p is CompanyPermissions.SalesCreate
            or CompanyPermissions.SalesDeliver or CompanyPermissions.InvoiceIssue)));

    public void Initialize(CompanyAccess company)
    {
        if (Company is not null)
            throw new InvalidOperationException("The company is already selected for this request.");
        Company = company;
        permissions = company.IsOwner ? CompanyPermissions.All : [CompanyPermissions.ProfileRead];
    }

    public void ApplyRole(CompanyRole role)
    {
        if (Company?.Id != role.TenantId || Company.RoleId != role.Id || Company.IsOwner)
            throw new InvalidOperationException("Role does not match the selected membership.");
        permissions = CompanyPermissions.Delegable.Intersect(role.Permissions)
            .Append(CompanyPermissions.ProfileRead).ToArray();
    }
}
