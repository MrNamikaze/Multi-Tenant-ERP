namespace Erp.Domain.Modules.Tenancy;

public sealed class CompanyRole(Guid tenantId) : ITenantOwned
{
    public Guid TenantId { get; private set; } = tenantId;
    public Guid Id { get; private set; } = Guid.NewGuid();
    public string Name { get; private set; } = "";
    public string NormalizedName { get; private set; } = "";
    public string[] Permissions { get; private set; } = [];

    public void Configure(string name, IEnumerable<string> permissions)
    {
        name = name.Trim();
        var normalized = name.ToUpperInvariant();
        if (name.Length is 0 or > 64 || normalized is "OWNER" or "MEMBER")
            throw new ArgumentException("Choose a role name of up to 64 characters other than Owner or Member.");
        var codes = permissions.Distinct().Order(StringComparer.Ordinal).ToArray();
        if (codes.Except(CompanyPermissions.Delegable).Any())
            throw new ArgumentException("Select permissions from the available list.");
        Name = name;
        NormalizedName = normalized;
        Permissions = codes;
    }
}
