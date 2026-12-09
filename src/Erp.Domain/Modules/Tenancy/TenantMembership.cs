namespace Erp.Domain.Modules.Tenancy;

public sealed class TenantMembership(Guid tenantId, string userId, bool isOwner)
{
    public Guid TenantId { get; private set; } = tenantId;
    public string UserId { get; private set; } = userId;
    public bool IsOwner { get; private set; } = isOwner;
    public bool IsActive { get; private set; } = true;
}
