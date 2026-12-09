namespace Erp.Domain.Modules.Tenancy;

public interface ITenantOwned
{
    Guid TenantId { get; }
}

public sealed class CompanyProfile(Guid tenantId) : ITenantOwned
{
    public Guid TenantId { get; private set; } = tenantId;
    public string Description { get; private set; } = "";

    public void SetDescription(string description)
    {
        if (description.Length > 1000)
            throw new ArgumentException("Use at most 1000 characters.", nameof(description));
        Description = description.Trim();
    }
}
