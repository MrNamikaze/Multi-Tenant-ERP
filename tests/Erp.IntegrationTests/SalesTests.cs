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

public class SalesTests
{
    [Fact]
    public async Task DeliveriesAndInvoicesRespectStockApprovalAndCompanyBoundaries()
    {
        await using var postgres = new PostgreSqlBuilder("postgres:17.7-alpine").Build();
        await postgres.StartAsync();
        await using var host = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.UseSetting("ConnectionStrings:Erp", postgres.GetConnectionString()));
        await using var scope = host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        await db.Database.MigrateAsync();
        using var owner = await Register(host, "seller@example.test");
        using var shipper = await Register(host, "shipper@example.test");
        var users = await db.Users.ToDictionaryAsync(x => x.Email!, x => x.Id);
        var ownerId = users["seller@example.test"];
        var north = new Tenant("north", "North");
        var south = new Tenant("south", "South");
        db.Tenants.AddRange(north, south);
        scope.ServiceProvider.GetRequiredService<TenantContext>().Initialize(new CompanyAccess
            { Id = north.Id, Slug = north.Slug, Name = north.Name, IsOwner = true });
        var role = new CompanyRole(north.Id);
        role.Configure("Shipping", [CompanyPermissions.SalesDeliver]);
        var member = new TenantMembership(north.Id, users["shipper@example.test"], false);
        member.AssignRole(role.Id);
        db.TenantMemberships.AddRange(member, new TenantMembership(north.Id, ownerId, true), new TenantMembership(south.Id, ownerId, true));
        var branch = new Branch(north.Id);
        branch.Update("HQ", "HQ", true);
        var warehouse = new Warehouse(north.Id) { BranchId = branch.Id };
        warehouse.Update("W", "Warehouse", true);
        var a = new Product(north.Id) { BaseUnit = "each" };
        a.Update("A", "Product A", true);
        var b = new Product(north.Id) { BaseUnit = "box" };
        b.Update("B", "Product B", true);
        var balance = new StockBalance(north.Id, a.Id, warehouse.Id);
        balance.Credit(10);
        db.AddRange(role, branch, warehouse, a, b, balance);
        await db.SaveChangesAsync();

        const string create = "/t/north/sales/new";
        Assert.Equal(HttpStatusCode.Forbidden, (await shipper.GetAsync(create)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsync(create, null)).StatusCode);
        var response = await PostForm(owner, create, create, new()
        {
            ["Number"] = "SO-01", ["Customer"] = "Sample Customer", ["Address"] = "Jakarta",
            ["WarehouseId"] = warehouse.Id.ToString(), ["ProductIds[0]"] = a.Id.ToString(), ["Quantities[0]"] = "10", ["Prices[0]"] = "15.50",
            ["ProductIds[1]"] = b.Id.ToString(), ["Quantities[1]"] = "2", ["Prices[1]"] = "20"
        });
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var order = response.Headers.Location!.OriginalString;
        Assert.Contains("195,00", await owner.GetStringAsync(order));
        Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync(order.Replace("/north/", "/south/"))).StatusCode);
        Task<HttpResponseMessage> Deliver(string number, Guid product, int quantity) =>
            PostForm(shipper, order, order + "/deliveries", new()
            { ["Number"] = number, ["ProductId"] = product.ToString(), ["Quantity"] = quantity.ToString() });
        Assert.Contains("Insufficient stock", await (await Deliver("D-B", b.Id, 2)).Content.ReadAsStringAsync());
        Assert.Empty(await db.Deliveries.ToListAsync());
        var duplicate = await Task.WhenAll(Deliver("D-A1", a.Id, 6), Deliver("D-A1", a.Id, 6));
        Assert.All(duplicate, r => Assert.Equal(HttpStatusCode.Redirect, r.StatusCode));
        Assert.Equal(4, (await db.StockBalances.AsNoTracking().SingleAsync()).OnHand);
        Assert.Contains("Partially delivered", await owner.GetStringAsync(order));
        var d1 = await db.Deliveries.SingleAsync();
        string InvoicePath(Guid id) => $"/t/north/sales/deliveries/{id}/invoice";
        Assert.Equal(HttpStatusCode.Forbidden, (await PostForm(shipper, order, InvoicePath(d1.Id), new() { ["number"] = "INV-01" })).StatusCode);
        var invoices = await Task.WhenAll(PostForm(owner, order, InvoicePath(d1.Id), new() { ["number"] = "INV-01" }),
            PostForm(owner, order, InvoicePath(d1.Id), new() { ["number"] = "INV-01" }));
        Assert.All(invoices, r => Assert.Equal(HttpStatusCode.Redirect, r.StatusCode));
        Assert.Equal(1, await db.SalesInvoices.CountAsync());
        var invoice = invoices[0].Headers.Location!.OriginalString;
        Assert.Contains("93,00", await owner.GetStringAsync(invoice));
        Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync(invoice.Replace("/north/", "/south/"))).StatusCode);

        var competing = await Task.WhenAll(Deliver("D-A2", a.Id, 4), Deliver("D-A3", a.Id, 4));
        Assert.Single(competing, r => r.StatusCode == HttpStatusCode.Redirect);
        Assert.Contains("exceeds", await competing.Single(r => r.StatusCode == HttpStatusCode.OK).Content.ReadAsStringAsync());
        Assert.Equal(0, (await db.StockBalances.AsNoTracking().SingleAsync()).OnHand);

        var bb = new StockBalance(north.Id, b.Id, warehouse.Id);
        bb.Credit(2);
        db.StockBalances.Add(bb);
        db.Workflows.Add(new WorkflowVersion { TenantId = north.Id, Action = StockAction.Out, Version = 1, Enabled = true,
            MinimumQuantity = 1, Approvers = [ownerId], PublisherId = ownerId });
        await db.SaveChangesAsync();
        Assert.Equal(HttpStatusCode.Redirect, (await Deliver("D-B", b.Id, 2)).StatusCode);
        var pending = await db.Deliveries.SingleAsync(x => x.Number == "D-B");
        Assert.Contains("posted delivery", await (await PostForm(owner, order, InvoicePath(pending.Id), new() { ["number"] = "INV-B" })).Content.ReadAsStringAsync());
        Assert.Equal(2, (await db.StockBalances.AsNoTracking().SingleAsync(x => x.ProductId == b.Id)).OnHand);
        var approval = $"/t/north/approvals/{pending.Id}";
        Assert.Equal(HttpStatusCode.Redirect, (await PostForm(owner, approval, approval + "/decision",
            new() { ["step"] = "1", ["outcome"] = "approve" })).StatusCode);
        Assert.Equal(0, (await db.StockBalances.AsNoTracking().SingleAsync(x => x.ProductId == b.Id)).OnHand);
        Assert.Contains("<strong>Delivered</strong>", await owner.GetStringAsync(order));
        Assert.Equal(HttpStatusCode.Redirect, (await PostForm(owner, order, InvoicePath(pending.Id), new() { ["number"] = "INV-B" })).StatusCode);
        Assert.Equal(2, await db.SalesInvoices.CountAsync());
        Assert.Equal(3, await db.StockMovements.CountAsync());
        var report = await owner.GetStringAsync("/t/north/reports?kind=invoices");
        Assert.Contains("133,00", report);
        Assert.Contains("INV-01", report);
        Assert.DoesNotContain("INV-01", await owner.GetStringAsync("/t/south/reports?kind=invoices"));
        Assert.Equal(HttpStatusCode.Forbidden, (await shipper.GetAsync("/t/north/reports")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await shipper.GetAsync("/t/north/reports/activity")).StatusCode);
        Assert.Contains("133,00", await owner.GetStringAsync("/t/north/reports/dashboard"));
        Assert.Contains("195,00", await owner.GetStringAsync("/t/north/reports?kind=sales"));
        Assert.Contains("No records", await owner.GetStringAsync("/t/north/reports?kind=purchases"));
        Assert.Contains("Delivery D-A1", await owner.GetStringAsync("/t/north/reports?kind=movements"));
        Assert.Contains("No records", await owner.GetStringAsync("/t/north/reports?kind=invoices&from=2000-01-01&to=2000-01-02"));
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.GetAsync("/t/north/reports?from=2026-02-02&to=2026-01-01")).StatusCode);
        var audit = await db.ActivityEvents.Where(x => x.Resource == "SalesInvoice").ToListAsync();
        Assert.Equal(2, audit.Count);
        Assert.All(audit, e => Assert.Equal(ownerId, e.ActorId));
        Assert.Contains("SalesInvoice", await owner.GetStringAsync("/t/north/reports/activity?resource=SalesInvoice"));
        Assert.DoesNotContain("SalesInvoice</td>", await owner.GetStringAsync("/t/south/reports/activity"));
        Assert.Equal(3, await db.ActivityEvents.CountAsync(x => x.Resource == "Delivery"));
        db.ActivityEvents.Remove(audit[0]);
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
    }
}
