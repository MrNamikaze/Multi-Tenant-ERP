using Erp.Domain.Modules.Tenancy;

namespace Erp.Domain.Modules.MasterData;

public abstract class MasterRecord(Guid tenantId) : ITenantOwned
{
    public Guid TenantId { get; private set; } = tenantId;
    public Guid Id { get; private set; } = Guid.NewGuid();
    public string Code { get; private set; } = "";
    public string Name { get; private set; } = "";
    public bool IsActive { get; private set; } = true;

    public void Update(string code, string name, bool isActive)
    {
        Code = code.Trim().ToUpperInvariant();
        Name = name.Trim();
        if (Code.Length is 0 or > 32 || Name.Length is 0 or > 160)
            throw new ArgumentException("Enter a code of up to 32 characters and a name of up to 160 characters.");
        IsActive = isActive;
    }
}

public sealed class Branch(Guid tenantId) : MasterRecord(tenantId)
{
    public string? Address { get; set; }
}

public sealed class Warehouse(Guid tenantId) : MasterRecord(tenantId)
{
    public Guid BranchId { get; set; }
}

public sealed class Product(Guid tenantId) : MasterRecord(tenantId)
{
    public string BaseUnit { get; set; } = "";
}

public sealed class Supplier(Guid tenantId) : MasterRecord(tenantId)
{
    public string? ContactEmail { get; set; }
}
