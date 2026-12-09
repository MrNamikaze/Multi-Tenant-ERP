using System.Text.RegularExpressions;

namespace Erp.Domain.Modules.Tenancy;

public sealed class Tenant
{
    public Tenant(string slug, string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(slug);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (slug.Length > 63 || !Regex.IsMatch(slug, @"\A[a-z0-9]+(?:-[a-z0-9]+)*\z"))
            throw new ArgumentException("Use lowercase letters, numbers and single hyphens.", nameof(slug));
        if (name.Trim().Length > 160)
            throw new ArgumentException("Use at most 160 characters.", nameof(name));

        Slug = slug;
        Name = name.Trim();
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public string Slug { get; private set; }
    public string Name { get; private set; }
    public string Status { get; private set; } = "active";
    public string Currency { get; private set; } = "IDR";
    public string Timezone { get; private set; } = "Asia/Jakarta";
}
