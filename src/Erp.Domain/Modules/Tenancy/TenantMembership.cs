namespace Erp.Domain.Modules.Tenancy;

public sealed class TenantMembership(Guid tenantId, string userId, bool isOwner)
{
    public Guid TenantId { get; private set; } = tenantId;
    public string UserId { get; private set; } = userId;
    public bool IsOwner { get; private set; } = isOwner;
    public bool IsActive { get; private set; } = true;
    public Guid? RoleId { get; private set; }

    public void AssignRole(Guid? roleId)
    {
        if (IsOwner || !IsActive)
            throw new InvalidOperationException("Only active non-owner memberships can be assigned a role.");
        RoleId = roleId;
    }
}
