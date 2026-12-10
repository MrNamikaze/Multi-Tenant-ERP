using System.Net;
using Erp.Application.Tenancy;
using Erp.Domain.Modules.Inventory;
using Erp.Domain.Modules.MasterData;
using Erp.Domain.Modules.Tenancy;
using Erp.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.PostgreSql;
using static Erp.IntegrationTests.BrowserForms;

namespace Erp.IntegrationTests;

public class InventoryTests
{
    [Fact]
    public async Task PostsAreAtomicTenantScopedAndSafeToRetry()
    {
        await using var postgres = new PostgreSqlBuilder("postgres:17.7-alpine").Build();
        await postgres.StartAsync();
        await using var host = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.UseSetting("ConnectionStrings:Erp", postgres.GetConnectionString()));
        await using var scope = host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        await db.Database.MigrateAsync();
        using var owner = await Register(host, "stock-owner@example.test");
        using var reader = await Register(host, "stock-reader@example.test");
        var ownerId = (await db.Users.SingleAsync(x => x.Email == "stock-owner@example.test")).Id;
        var readerId = (await db.Users.SingleAsync(x => x.Email == "stock-reader@example.test")).Id;
        var company = new Tenant("north", "North");
        var other = new Tenant("south", "South");
        db.Tenants.AddRange(company, other);
        scope.ServiceProvider.GetRequiredService<TenantContext>().Initialize(
            new CompanyAccess { Id = company.Id, Name = company.Name, Slug = company.Slug, IsOwner = true });
        var role = new CompanyRole(company.Id);
        role.Configure("Inventory reader", [CompanyPermissions.InventoryRead]);
        var membership = new TenantMembership(company.Id, readerId, false);
        membership.AssignRole(role.Id);
        db.TenantMemberships.AddRange(membership, new TenantMembership(company.Id, ownerId, true),
            new TenantMembership(other.Id, ownerId, true));
        db.CompanyRoles.Add(role);
        var branch = new Branch(company.Id);
        branch.Update("HQ", "Headquarters", true);
        var a = new Warehouse(company.Id) { BranchId = branch.Id };
        var b = new Warehouse(company.Id) { BranchId = branch.Id };
        a.Update("A", "Store A", true);
        b.Update("B", "Store B", true);
        var product = new Product(company.Id) { BaseUnit = "box" };
        product.Update("P1", "Demo product", true);
        db.AddRange(branch, a, b, product);
        await db.SaveChangesAsync();

        const string inventory = "/t/north/inventory";
        const string receipt = inventory + "/stock-in";
        const string issue = inventory + "/stock-out";
        const string transfer = inventory + "/stock-transfer";
        Dictionary<string, string> Fields(Guid? source, Guid? destination, int quantity) => new()
        {
            ["RequestId"] = Guid.NewGuid().ToString(), ["ProductId"] = product.Id.ToString(),
            ["SourceId"] = source?.ToString() ?? "", ["DestinationId"] = destination?.ToString() ?? "",
            ["Quantity"] = quantity.ToString(), ["Reference"] = "Inventory smoke"
        };
        Task<HttpResponseMessage> Submit(string route, Dictionary<string, string> fields) =>
            PostForm(owner, route, route, fields);
        var initial = Fields(null, a.Id, 10);
        Assert.Contains("Stock Transfer", await owner.GetStringAsync(inventory));
        Assert.Equal(HttpStatusCode.Forbidden, (await PostForm(reader, inventory, receipt, initial)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsync(receipt, null)).StatusCode);
        var repeated = await Task.WhenAll(Submit(receipt, initial), Submit(receipt, initial));
        Assert.All(repeated, r => Assert.Equal(HttpStatusCode.Redirect, r.StatusCode));
        Assert.Equal(10, (await db.StockBalances.AsNoTracking().SingleAsync()).OnHand);
        var conflict = new Dictionary<string, string>(initial) { ["Quantity"] = "20" };
        Assert.Contains("already been used", await (await Submit(receipt, conflict)).Content.ReadAsStringAsync());
        Assert.Contains("warehouses must differ", await (await Submit(transfer, Fields(a.Id, a.Id, 1))).Content.ReadAsStringAsync());
        var competing = await Task.WhenAll(Submit(transfer, Fields(a.Id, b.Id, 7)), Submit(transfer, Fields(a.Id, b.Id, 7)));
        Assert.Single(competing, r => r.StatusCode == HttpStatusCode.Redirect);
        Assert.Contains("Insufficient stock", await competing.Single(r => r.StatusCode == HttpStatusCode.OK).Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Redirect, (await Submit(issue, Fields(b.Id, null, 2))).StatusCode);
        var balances = await db.StockBalances.AsNoTracking().ToDictionaryAsync(s => s.WarehouseId);
        Assert.Equal(3, balances[a.Id].OnHand);
        Assert.Equal(5, balances[b.Id].OnHand);
        Assert.Equal(3, await db.StockMovements.CountAsync());
        Assert.All(await db.StockMovements.ToListAsync(), m => Assert.Equal(ownerId, m.ActorId));
        Assert.Contains("Inventory smoke", await reader.GetStringAsync(inventory));
        Assert.DoesNotContain("Inventory smoke", await owner.GetStringAsync("/t/south/inventory"));
        var foreign = await PostForm(owner, "/t/south/inventory/stock-in", "/t/south/inventory/stock-in", Fields(null, a.Id, 1));
        Assert.Contains("active product from this company", await foreign.Content.ReadAsStringAsync());
        var editProduct = $"/t/north/master/products/{product.Id}";
        var unitChange = await PostForm(owner, editProduct, editProduct, new()
        {
            ["Code"] = product.Code, ["Name"] = product.Name, ["BaseUnit"] = "piece", ["IsActive"] = "true"
        });
        Assert.Contains("base unit is fixed", await unitChange.Content.ReadAsStringAsync());
    }
}
