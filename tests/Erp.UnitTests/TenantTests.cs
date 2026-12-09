using Erp.Domain.Modules.Tenancy;

namespace Erp.UnitTests;

public class TenantTests
{
    [Theory]
    [InlineData("Company-A")]
    [InlineData("-company")]
    [InlineData("company--a")]
    [InlineData("company\n")]
    public void RejectsInvalidSlug(string slug) =>
        Assert.Throws<ArgumentException>(() => new Tenant(slug, "Company A"));

    [Fact]
    public void CreatesActiveTenantWithIdrCurrency()
    {
        var tenant = new Tenant("company-a", " Company A ");
        Assert.Equal("Company A", tenant.Name);
        Assert.Equal("active", tenant.Status);
        Assert.Equal("IDR", tenant.Currency);
        Assert.NotEqual(Guid.Empty, tenant.Id);
    }
}
