using System.Net;
using Erp.Application.Tenancy;
using Erp.Domain.Modules.Tenancy;
using Erp.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.PostgreSql;
using static Erp.IntegrationTests.BrowserForms;

namespace Erp.IntegrationTests;

public class CompanyTests
{
    [Fact]
    public async Task CompanyAccessAndProfilesAreIsolatedAcrossRequests()
    {
        await using var postgres = new PostgreSqlBuilder("postgres:17.7-alpine").Build();
        await postgres.StartAsync();
        await using var host = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.UseSetting("ConnectionStrings:Erp", postgres.GetConnectionString()));
        await using var scope = host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        await db.Database.MigrateAsync();

        using var alice = await Register(host, "alice@example.test");
        using var bob = await Register(host, "bob@example.test");
        var a = new Tenant("alpha", "Alpha Company");
        var b = new Tenant("beta", "Beta Company");
        var aliceId = (await db.Users.SingleAsync(x => x.Email == "alice@example.test")).Id;
        var bobId = (await db.Users.SingleAsync(x => x.Email == "bob@example.test")).Id;
        var member = new TenantMembership(b.Id, aliceId, false);
        db.Tenants.AddRange(a, b);
        db.TenantMemberships.AddRange(new TenantMembership(a.Id, aliceId, true),
            new TenantMembership(b.Id, bobId, true), member);
        await db.SaveChangesAsync();

        Assert.Contains("Alpha Company", await alice.GetStringAsync("/companies"));
        Assert.Contains("Beta Company", await alice.GetStringAsync("/companies"));
        Assert.DoesNotContain("Alpha Company", await bob.GetStringAsync("/companies"));
        var bobDashboard = await bob.GetStringAsync("/dashboard");
        Assert.Contains("Beta Company", bobDashboard);
        Assert.DoesNotContain("Alpha Company", bobDashboard);
        Assert.Contains("Alpha Company", await alice.GetStringAsync("/dashboard"));
        Assert.Contains("/t/alpha/access/users", await alice.GetStringAsync("/t/alpha"));
        Assert.DoesNotContain("/t/beta/access/users", await alice.GetStringAsync("/t/beta"));
        Assert.Equal(HttpStatusCode.NotFound, (await bob.GetAsync("/t/alpha")).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await PostForm(alice, "/t/alpha", "/t/alpha",
            new() { ["Description"] = "Alpha details" })).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await PostForm(bob, "/t/beta", "/t/beta",
            new() { ["Description"] = "Beta details" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await PostForm(alice, "/t/beta", "/t/beta",
            new() { ["Description"] = "Unauthorized change" })).StatusCode);
        var views = await Task.WhenAll(alice.GetStringAsync("/t/alpha"), alice.GetStringAsync("/t/beta"));
        Assert.Contains("Alpha details", views[0]);
        Assert.DoesNotContain("Beta details", views[0]);
        Assert.Contains("Beta details", views[1]);
        Assert.DoesNotContain("Alpha details", views[1]);

        Assert.Empty(await db.CompanyProfiles.ToListAsync());
        db.CompanyProfiles.Add(new CompanyProfile(a.Id));
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        db.ChangeTracker.Clear();
        await using var otherScope = host.Services.CreateAsyncScope();
        otherScope.ServiceProvider.GetRequiredService<TenantContext>()
            .Initialize(new CompanyAccess { Id = a.Id, Name = a.Name, Slug = a.Slug, IsOwner = true });
        var scopedDb = otherScope.ServiceProvider.GetRequiredService<ErpDbContext>();
        scopedDb.Remove(new CompanyProfile(b.Id));
        Assert.Throws<InvalidOperationException>(() => scopedDb.SaveChanges());

        db.Attach(member).Property(x => x.IsActive).CurrentValue = false;
        await db.SaveChangesAsync();
        Assert.Equal(HttpStatusCode.NotFound, (await alice.GetAsync("/t/beta")).StatusCode);
        Assert.DoesNotContain("Beta Company", await alice.GetStringAsync("/companies"));
        Assert.DoesNotContain("Beta Company", await alice.GetStringAsync("/dashboard"));
        db.Attach(a).Property(x => x.Status).CurrentValue = "suspended";
        await db.SaveChangesAsync();
        Assert.Equal(HttpStatusCode.NotFound, (await alice.GetAsync("/t/alpha")).StatusCode);
        Assert.Contains("no active company memberships", await alice.GetStringAsync("/companies"));
    }

    [Fact]
    public async Task OwnerCanDelegateAndRevokePermissionsWithinOneCompany()
    {
        await using var postgres = new PostgreSqlBuilder("postgres:17.7-alpine").Build();
        await postgres.StartAsync();
        await using var host = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.UseSetting("ConnectionStrings:Erp", postgres.GetConnectionString()));
        await using var scope = host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        await db.Database.MigrateAsync();
        using var owner = await Register(host, "owner@example.test");
        using var member = await Register(host, "member@example.test");
        var alpha = new Tenant("alpha", "Alpha");
        var beta = new Tenant("beta", "Beta");
        var ownerId = (await db.Users.SingleAsync(x => x.Email == "owner@example.test")).Id;
        var memberId = (await db.Users.SingleAsync(x => x.Email == "member@example.test")).Id;
        db.Tenants.AddRange(alpha, beta);
        db.TenantMemberships.AddRange(new TenantMembership(alpha.Id, ownerId, true),
            new TenantMembership(beta.Id, ownerId, true), new TenantMembership(beta.Id, memberId, false));
        await db.SaveChangesAsync();

        const string users = "/t/alpha/access/users";
        const string create = "/t/alpha/access/roles/new";
        Assert.Equal(HttpStatusCode.NotFound, (await member.GetAsync(users)).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await PostForm(owner, users, users,
            new() { ["email"] = "member@example.test" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await member.GetAsync(users)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await member.GetAsync(create)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsync(create, null)).StatusCode);
        var invalid = await PostForm(owner, create, create,
            new() { ["Name"] = "Editor", ["Permissions"] = CompanyPermissions.RolesManage });
        Assert.Contains("available list", await invalid.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Redirect, (await PostForm(owner, create, create,
            new() { ["Name"] = "Editor", ["Permissions"] = CompanyPermissions.ProfileEdit })).StatusCode);
        var roleId = await db.CompanyRoles.IgnoreQueryFilters().Where(x => x.TenantId == alpha.Id)
            .Select(x => x.Id).SingleAsync();
        var assign = $"{users}/{memberId}/role";
        var grant = new Dictionary<string, string> { ["roleId"] = roleId.ToString() };
        Assert.Equal(HttpStatusCode.NotFound, (await PostForm(owner, users,
            $"/t/beta/access/users/{memberId}/role", grant)).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await PostForm(owner, users, assign, grant)).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await PostForm(member, "/t/alpha", "/t/alpha",
            new() { ["Description"] = "Updated by editor" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await PostForm(member, "/t/beta", "/t/beta",
            new() { ["Description"] = "Another company" })).StatusCode);
        var edit = $"/t/alpha/access/roles/{roleId}";
        Assert.Equal(HttpStatusCode.Redirect, (await PostForm(owner, edit, edit,
            new() { ["Name"] = "Directory reader", ["Permissions"] = CompanyPermissions.UsersRead })).StatusCode);
        Assert.Contains("member@example.test", await member.GetStringAsync(users));
        Assert.Equal(HttpStatusCode.Forbidden, (await PostForm(member, users, assign, grant)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await PostForm(member, "/t/alpha", "/t/alpha",
            new() { ["Description"] = "Revoked" })).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await PostForm(owner, users, assign, [])).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await member.GetAsync(users)).StatusCode);
    }

    private static async Task<HttpClient> Register(WebApplicationFactory<Program> host, string email)
    {
        var client = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        const string password = "Synthetic-Password-42";
        var result = await PostForm(client, "/account/register", "/account/register", new()
        {
            ["Email"] = email, ["Password"] = password, ["ConfirmPassword"] = password
        });
        Assert.Equal(HttpStatusCode.Redirect, result.StatusCode);
        return client;
    }
}
