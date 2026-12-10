using System.Net;
using Erp.Application.Tenancy;
using Erp.Domain.Modules.Approval;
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

public class PurchasingTests
{
    [Fact]
    public async Task RequestToReceiptRespectsQuantitiesApprovalAndTenantAccess()
    {
        await using var postgres = new PostgreSqlBuilder("postgres:17.7-alpine").Build();
        await postgres.StartAsync();
        await using var host = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.UseSetting("ConnectionStrings:Erp", postgres.GetConnectionString()));
        await using var scope = host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        await db.Database.MigrateAsync();
        using var owner = await Register(host, "buyer@example.test");
        using var receiver = await Register(host, "receiver@example.test");
        var north = new Tenant("north", "North");
        var south = new Tenant("south", "South");
        var users = await db.Users.ToDictionaryAsync(x => x.Email!, x => x.Id);
        var buyerId = users["buyer@example.test"];
        db.Tenants.AddRange(north, south);
        scope.ServiceProvider.GetRequiredService<TenantContext>().Initialize(new CompanyAccess
            { Id = north.Id, Slug = north.Slug, Name = north.Name, IsOwner = true });
        var role = new CompanyRole(north.Id);
        role.Configure("Receiving", [CompanyPermissions.PurchaseReceive]);
        var member = new TenantMembership(north.Id, users["receiver@example.test"], false);
        member.AssignRole(role.Id);
        db.TenantMemberships.AddRange(new TenantMembership(north.Id, buyerId, true), new TenantMembership(south.Id, buyerId, true), member);
        var branch = new Branch(north.Id);
        branch.Update("N", "Northern", true);
        var warehouse = new Warehouse(north.Id) { BranchId = branch.Id };
        warehouse.Update("WH", "Main", true);
        var supplier = new Supplier(north.Id);
        supplier.Update("SUP", "Vendor", true);
        var a = new Product(north.Id) { BaseUnit = "each" };
        var b = new Product(north.Id) { BaseUnit = "box" };
        a.Update("A", "Product A", true);
        b.Update("B", "Product B", true);
        db.AddRange(role, branch, warehouse, supplier, a, b);
        await db.SaveChangesAsync();

        const string purchasing = "/t/north/purchasing";
        const string create = purchasing + "/requests/new";
        Assert.Contains("New purchase request", await owner.GetStringAsync(purchasing));
        Assert.Equal(HttpStatusCode.Forbidden, (await receiver.GetAsync(create)).StatusCode);
        var submitted = await PostForm(owner, create, create, new()
        {
            ["Number"] = "pr-01", ["Purpose"] = "Restock", ["ProductIds[0]"] = a.Id.ToString(), ["Quantities[0]"] = "10",
            ["ProductIds[1]"] = b.Id.ToString(), ["Quantities[1]"] = "2"
        });
        Assert.Equal(HttpStatusCode.Redirect, submitted.StatusCode);
        var request = submitted.Headers.Location!.OriginalString;
        Assert.Contains("Product B", await owner.GetStringAsync(request));
        Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync(request.Replace("/north/", "/south/"))).StatusCode);
        var po = new Dictionary<string,string>
        {
            ["Number"] = "po-01", ["SupplierId"] = supplier.Id.ToString(), ["WarehouseId"] = warehouse.Id.ToString(),
            ["ProductIds[0]"] = a.Id.ToString(), ["Prices[0]"] = "15.50", ["ProductIds[1]"] = b.Id.ToString(), ["Prices[1]"] = "20"
        };
        Assert.Equal(HttpStatusCode.Forbidden, (await PostForm(receiver, request, request + "/order", po)).StatusCode);
        var issued = await PostForm(owner, request, request + "/order", po);
        Assert.Equal(HttpStatusCode.Redirect, issued.StatusCode);
        var order = issued.Headers.Location!.OriginalString;
        Assert.Contains("195,00", await owner.GetStringAsync(order));
        Assert.Contains("PO-01", await owner.GetStringAsync(purchasing));
        Assert.Empty(await db.StockMovements.ToListAsync());

        Task<HttpResponseMessage> Receive(string number, Guid product, int qty) =>
            PostForm(receiver, order, order + "/receipts", new() { ["Number"] = number, ["ProductId"] = product.ToString(), ["Quantity"] = qty.ToString() });
        warehouse.Update("WH", "Main", false);
        await db.SaveChangesAsync();
        Assert.Contains("active warehouses", await (await Receive("GR-1", a.Id, 6)).Content.ReadAsStringAsync());
        Assert.Empty(await db.GoodsReceipts.ToListAsync());
        warehouse.Update("WH", "Main", true);
        await db.SaveChangesAsync();
        var duplicate = await Task.WhenAll(Receive("GR-1", a.Id, 6), Receive("GR-1", a.Id, 6));
        Assert.All(duplicate, r => Assert.Equal(HttpStatusCode.Redirect, r.StatusCode));
        Assert.Equal(1, await db.GoodsReceipts.CountAsync());
        Assert.Contains("Partially received", await receiver.GetStringAsync(order));
        var competing = await Task.WhenAll(Receive("GR-2", a.Id, 4), Receive("GR-3", a.Id, 4));
        Assert.Single(competing, r => r.StatusCode == HttpStatusCode.Redirect);
        Assert.Contains("exceeds", await competing.Single(r => r.StatusCode == HttpStatusCode.OK).Content.ReadAsStringAsync());
        Assert.Equal(10, (await db.StockBalances.SingleAsync()).OnHand);

        db.Workflows.Add(new WorkflowVersion { TenantId = north.Id, Action = StockAction.In, Version = 1, Enabled = true,
            MinimumQuantity = 1, Approvers = [buyerId], PublisherId = buyerId });
        await db.SaveChangesAsync();
        Assert.Equal(HttpStatusCode.Redirect, (await Receive("GR-4", b.Id, 2)).StatusCode);
        Assert.Contains("Pending approval", await receiver.GetStringAsync(order));
        Assert.Equal(2, await db.StockMovements.CountAsync());
        Assert.Contains("exceeds", await (await Receive("GR-5", b.Id, 1)).Content.ReadAsStringAsync());
        async Task Decide(string number, string outcome)
        {
            var id = (await db.GoodsReceipts.SingleAsync(x => x.Number == number)).Id;
            var detail = $"/t/north/approvals/{id}";
            var result = await PostForm(owner, detail, detail + "/decision", new() { ["step"] = "1", ["outcome"] = outcome, ["comment"] = "Review" });
            Assert.Equal(HttpStatusCode.Redirect, result.StatusCode);
        }
        await Decide("GR-4", "reject");
        Assert.Equal(HttpStatusCode.Redirect, (await Receive("GR-5", b.Id, 2)).StatusCode);
        await Decide("GR-5", "approve");
        Assert.Contains("Closed", await receiver.GetStringAsync(order));
        Assert.Equal(3, await db.StockMovements.CountAsync());
        Assert.Equal(2, (await db.StockBalances.AsNoTracking().SingleAsync(x => x.ProductId == b.Id)).OnHand);
    }
}

