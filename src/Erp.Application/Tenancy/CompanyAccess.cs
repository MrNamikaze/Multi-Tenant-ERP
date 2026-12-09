namespace Erp.Application.Tenancy;

public sealed record CompanyAccess
{
    public required Guid Id { get; init; }
    public required string Name { get; init; }
    public required string Slug { get; init; }
    public required bool IsOwner { get; init; }
}

public sealed class TenantContext
{
    public CompanyAccess? Company { get; private set; }

    public void Initialize(CompanyAccess company)
    {
        if (Company is not null)
            throw new InvalidOperationException("The company is already selected for this request.");
        Company = company;
    }
}
