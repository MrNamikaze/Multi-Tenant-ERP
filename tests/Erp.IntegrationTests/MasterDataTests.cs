using System.Net;
using Erp.Application.Tenancy;
using Erp.Domain.Modules.MasterData;
using Erp.Domain.Modules.Tenancy;
using Erp.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Testcontainers.PostgreSql;
using static Erp.IntegrationTests.BrowserForms;

namespace Erp.IntegrationTests;

public class MasterDataTests
{
    [Fact]
    public async Task MasterDataFormsPersistCompanyRecordsAndProtectRelationships()
    {
        await using var postgres = new PostgreSqlBuilder("postgres:17.7-alpine").Build();
        await postgres.StartAsync();
        await using var host = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.UseSetting("ConnectionStrings:Erp", postgres.GetConnectionString()));
        await using var scope = host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        await db.Database.MigrateAsync();
        using var owner = await Register(host, "owner@example.test");
        using var staff = await Register(host, "staff@example.test");
        var ownerId = (await db.Users.SingleAsync(x => x.Email == "owner@example.test")).Id;
        var staffId = (await db.Users.SingleAsync(x => x.Email == "staff@example.test")).Id;
        var alpha = new Tenant("alpha", "Alpha");
        var beta = new Tenant("beta", "Beta");
        var membership = new TenantMembership(alpha.Id, staffId, false);
        db.Tenants.AddRange(alpha, beta);
        db.TenantMemberships.AddRange(new TenantMembership(alpha.Id, ownerId, true),
            new TenantMembership(beta.Id, ownerId, true), membership);
        await db.SaveChangesAsync();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Initialize(
            new CompanyAccess { Id = alpha.Id, Name = alpha.Name, Slug = alpha.Slug, IsOwner = true });

        const string prefix = "/t/alpha/master/";
        Assert.Equal(HttpStatusCode.Forbidden, (await staff.GetAsync(prefix + "products")).StatusCode);
        var reader = new CompanyRole(alpha.Id);
        reader.Configure("Catalog reader", [CompanyPermissions.MasterRead]);
        membership.AssignRole(reader.Id);
        db.CompanyRoles.Add(reader);
        await db.SaveChangesAsync();
        Assert.Equal(HttpStatusCode.Forbidden, (await staff.GetAsync(prefix + "products/new")).StatusCode);

        async Task Create(string resource, string field, string value)
        {
            var path = prefix + resource + "/new";
            Assert.Contains($"href=\"{path}\"", await owner.GetStringAsync(prefix + resource));
            var result = await PostForm(owner, path, path, new()
            {
                ["Code"] = "ref-1", ["Name"] = resource + " sample", [field] = value, ["IsActive"] = "true"
            });
            Assert.Equal(HttpStatusCode.Redirect, result.StatusCode);
            Assert.Equal(prefix + resource, result.Headers.Location?.OriginalString);
            Assert.Contains(resource + " sample", await staff.GetStringAsync(prefix + resource));
        }
        await Create("branches", "Address", "Jakarta");
        var branch = await db.Set<Branch>().SingleAsync();
        await Create("warehouses", "BranchId", branch.Id.ToString());
        await Create("products", "BaseUnit", "piece");
        await Create("suppliers", "ContactEmail", "sales@example.test");
        Assert.Equal(branch.Id, (await db.Set<Warehouse>().SingleAsync()).BranchId);
        Assert.Equal("sales@example.test", (await db.Set<Supplier>().SingleAsync()).ContactEmail);
        var product = await db.Set<Product>().AsNoTracking().SingleAsync();
        Assert.Equal("REF-1", product.Code);
        var detail = prefix + "products/" + product.Id;
        Assert.Contains($"href=\"{detail}\"", await staff.GetStringAsync(prefix + "products"));
        Assert.Contains("piece", await staff.GetStringAsync(detail));
        Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync($"/t/beta/master/products/{product.Id}")).StatusCode);
        var update = new Dictionary<string, string>
        {
            ["Code"] = "REF-1", ["Name"] = "Updated product", ["BaseUnit"] = "box", ["IsActive"] = "false"
        };
        Assert.Equal(HttpStatusCode.Forbidden, (await PostForm(staff, detail, detail, update)).StatusCode);
        reader.Configure("Catalog manager", [CompanyPermissions.MasterManage]);
        await db.SaveChangesAsync();
        Assert.Equal(HttpStatusCode.Redirect, (await PostForm(staff, detail, detail, update)).StatusCode);
        Assert.Contains("Updated product", await owner.GetStringAsync(prefix + "products?status=inactive&search=ref-1"));
        Assert.DoesNotContain("Updated product", await owner.GetStringAsync(prefix + "products?status=active"));
        var duplicate = await PostForm(owner, detail, prefix + "products/new", update);
        Assert.Contains("already in use", await duplicate.Content.ReadAsStringAsync());
        for (int i = 0; i < 26; i++)
        {
            var extra = new Product(alpha.Id) { BaseUnit = "each" };
            extra.Update($"P{i:D2}", $"Catalog {i:D2}", true);
            db.Add(extra);
        }
        await db.SaveChangesAsync();
        var first = await owner.GetStringAsync(prefix + "products?search=Catalog");
        Assert.Contains("Catalog 24", first);
        Assert.DoesNotContain("Catalog 25", first);
        var nextLink = System.Text.RegularExpressions.Regex.Match(first, """href="([^"]+)">Next</a>""");
        Assert.True(nextLink.Success);
        Assert.Contains("Catalog 25", await owner.GetStringAsync(WebUtility.HtmlDecode(nextLink.Groups[1].Value)));
        Assert.Equal(HttpStatusCode.Redirect, (await PostForm(owner, detail, "/t/beta/master/products/new", update)).StatusCode);
        const string otherWarehouse = "/t/beta/master/warehouses/new";
        var invalidBranch = await PostForm(owner, otherWarehouse, otherWarehouse, new()
        {
            ["Code"] = "WH", ["Name"] = "Other warehouse", ["BranchId"] = branch.Id.ToString()
        });
        Assert.Contains("available branch", await invalidBranch.Content.ReadAsStringAsync());

        await using var betaScope = host.Services.CreateAsyncScope();
        betaScope.ServiceProvider.GetRequiredService<TenantContext>().Initialize(
            new CompanyAccess { Id = beta.Id, Name = beta.Name, Slug = beta.Slug, IsOwner = true });
        var betaDb = betaScope.ServiceProvider.GetRequiredService<ErpDbContext>();
        var invalid = new Warehouse(beta.Id) { BranchId = branch.Id };
        invalid.Update("WH", "Other warehouse", true);
        betaDb.Add(invalid);
        var error = await Assert.ThrowsAsync<DbUpdateException>(() => betaDb.SaveChangesAsync());
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, Assert.IsType<PostgresException>(error.InnerException).SqlState);
    }
}
