using System.Net;
using Erp.Application.Tenancy;
using Erp.Domain.Modules.Approval;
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

public class ApprovalTests
{
    [Fact]
    public async Task PublishedStepsAreFrozenAndOnlyFinalApprovalPostsStock()
    {
        await using var postgres = new PostgreSqlBuilder("postgres:17.7-alpine").Build();
        await postgres.StartAsync();
        await using var host = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.UseSetting("ConnectionStrings:Erp", postgres.GetConnectionString()));
        await using var scope = host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        await db.Database.MigrateAsync();
        const string firstEmail = "reviewer@example.test";
        const string lastEmail = "final@example.test";
        using var owner = await Register(host, "owner@example.test");
        using var first = await Register(host, firstEmail);
        using var last = await Register(host, lastEmail);
        var company = new Tenant("north", "North");
        var other = new Tenant("south", "South");
        db.Tenants.AddRange(company, other);
        scope.ServiceProvider.GetRequiredService<TenantContext>().Initialize(
            new CompanyAccess { Id = company.Id, Name = company.Name, Slug = company.Slug, IsOwner = true });
        var role = new CompanyRole(company.Id);
        role.Configure("Reviewer", [CompanyPermissions.Decide]);
        db.CompanyRoles.Add(role);
        var users = await db.Users.ToDictionaryAsync(x => x.Email!, x => x.Id);
        var ownerId = users["owner@example.test"];
        db.TenantMemberships.AddRange(new TenantMembership(company.Id, ownerId, true), new TenantMembership(other.Id, ownerId, true));
        foreach (var email in new[] { firstEmail, lastEmail })
        {
            var member = new TenantMembership(company.Id, users[email], false);
            member.AssignRole(role.Id);
            db.TenantMemberships.Add(member);
        }
        var branch = new Branch(company.Id);
        branch.Update("HQ", "HQ", true);
        var wh = new Warehouse(company.Id) { BranchId = branch.Id };
        wh.Update("MAIN", "Main", true);
        var product = new Product(company.Id) { BaseUnit = "box" };
        product.Update("SKU", "Stock item", true);
        db.AddRange(branch, wh, product);
        await db.SaveChangesAsync();

        const string rules = "/t/north/approvals/workflows/In";
        const string receipt = "/t/north/inventory/stock-in";
        const string inbox = "/t/north/approvals";
        Task<HttpResponseMessage> Publish(int version, string emails) => PostForm(owner, rules, rules, new()
        {
            ["Version"] = version.ToString(), ["Enabled"] = "true", ["MinimumQuantity"] = "5", ["Emails"] = emails
        });
        Dictionary<string,string> Fields(Guid id, int quantity) => new()
        {
            ["RequestId"] = id.ToString(), ["ProductId"] = product.Id.ToString(), ["DestinationId"] = wh.Id.ToString(),
            ["Quantity"] = quantity.ToString(), ["Reference"] = "Delivery"
        };
        Task<HttpResponseMessage> Decide(HttpClient browser, string detail, int step, string outcome, string reason = "") =>
            PostForm(browser, inbox, detail + "/decision", new() { ["step"] = step.ToString(), ["outcome"] = outcome, ["comment"] = reason });

        Assert.Equal(HttpStatusCode.Forbidden, (await first.GetAsync(rules)).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await Publish(0, firstEmail + "\n" + lastEmail)).StatusCode);
        Assert.Contains("Another version", await (await Publish(0, firstEmail)).Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Redirect, (await PostForm(owner, receipt, receipt, Fields(Guid.NewGuid(), 2))).StatusCode);
        var requestId = Guid.NewGuid();
        var details = inbox + "/" + requestId;
        var submitted = await PostForm(owner, receipt, receipt, Fields(requestId, 5));
        Assert.Equal(details, submitted.Headers.Location?.OriginalString);
        Assert.Contains("Workflow version 1", await owner.GetStringAsync(details));
        Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync("/t/south/approvals/" + requestId)).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await PostForm(owner, receipt, receipt, Fields(requestId, 5))).StatusCode);
        Assert.Equal(1, await db.ApprovalRequests.CountAsync());
        Assert.Equal(HttpStatusCode.Redirect, (await Publish(1, firstEmail)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Decide(last, details, 1, "approve")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Decide(owner, details, 1, "approve")).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await Decide(first, details, 1, "approve")).StatusCode);
        Assert.Equal(2, (await db.StockBalances.AsNoTracking().SingleAsync()).OnHand);

        // A temporarily unavailable product must leave the last step open without writing stock.
        product.Update(product.Code, product.Name, false);
        await db.SaveChangesAsync();
        Assert.Equal(HttpStatusCode.Conflict, (await Decide(last, details, 2, "approve")).StatusCode);
        Assert.Equal(1, await db.Decisions.CountAsync());
        product.Update(product.Code, product.Name, true);
        await db.SaveChangesAsync();
        var competing = await Task.WhenAll(Decide(last, details, 2, "approve"), Decide(last, details, 2, "approve"));
        Assert.Single(competing, x => x.StatusCode == HttpStatusCode.Redirect);
        Assert.Single(competing, x => x.StatusCode == HttpStatusCode.Conflict);
        Assert.Equal(7, (await db.StockBalances.AsNoTracking().SingleAsync()).OnHand);
        Assert.Equal(ApprovalStatus.Approved, (await db.ApprovalRequests.AsNoTracking().SingleAsync()).Status);
        var secondId = Guid.NewGuid();
        var second = inbox + "/" + secondId;
        await PostForm(owner, receipt, receipt, Fields(secondId, 6));
        Assert.Contains("Workflow version 2", await first.GetStringAsync(second));
        Assert.Equal(HttpStatusCode.BadRequest, (await Decide(first, second, 1, "reject")).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await Decide(first, second, 1, "reject", "Wrong delivery")).StatusCode);
        Assert.Contains("Wrong delivery", await first.GetStringAsync(second));
        Assert.Equal(7, (await db.StockBalances.AsNoTracking().SingleAsync()).OnHand);
        Assert.Equal(2, await db.StockMovements.CountAsync());
        var disabled = await PostForm(owner, rules, rules, new()
        {
            ["Version"] = "2", ["Enabled"] = "false", ["MinimumQuantity"] = "1"
        });
        Assert.Equal(HttpStatusCode.Redirect, disabled.StatusCode);
        Assert.Equal(second, (await PostForm(owner, receipt, receipt, Fields(secondId, 6))).Headers.Location?.OriginalString);
        Assert.Equal("/t/north/inventory", (await PostForm(owner, receipt, receipt, Fields(Guid.NewGuid(), 6))).Headers.Location?.OriginalString);
        Assert.Equal(13, (await db.StockBalances.AsNoTracking().SingleAsync()).OnHand);
    }
}
