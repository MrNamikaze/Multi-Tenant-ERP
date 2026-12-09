using System.Net;
using System.Text.RegularExpressions;
using Erp.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.PostgreSql;

namespace Erp.IntegrationTests;

public class AccountTests
{
    [Fact]
    public async Task BrowserCanRegisterLogOutAndLogInWithPostgresIdentity()
    {
        await using var postgres = new PostgreSqlBuilder("postgres:17.7-alpine").Build();
        await postgres.StartAsync();
        await using var host = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.UseSetting("ConnectionStrings:Erp", postgres.GetConnectionString()));
        await using var scope = host.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        await database.Database.MigrateAsync();
        using var browser = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

        const string email = "member@example.test";
        const string password = "Synthetic-Password-42";
        var credentials = new Dictionary<string, string> { ["Email"] = email, ["Password"] = password };
        var registration = new Dictionary<string, string>(credentials) { ["ConfirmPassword"] = "mismatch" };
        var invalid = await PostForm(browser, "/account/register", "/account/register", registration);
        Assert.Equal(HttpStatusCode.OK, invalid.StatusCode);
        Assert.Empty(await database.Users.ToListAsync());

        registration["ConfirmPassword"] = password;
        var created = await PostForm(browser, "/account/register", "/account/register", registration);
        Assert.Equal(HttpStatusCode.Redirect, created.StatusCode);
        Assert.Contains(email, await browser.GetStringAsync("/"));
        var user = await database.Users.AsNoTracking().SingleAsync();
        Assert.NotNull(user.PasswordHash);
        Assert.NotEqual(password, user.PasswordHash);
        Assert.Empty(await database.Tenants.ToListAsync());

        var getLogout = await browser.GetAsync("/account/logout");
        Assert.Contains(getLogout.StatusCode, new[] { HttpStatusCode.NotFound, HttpStatusCode.MethodNotAllowed });
        Assert.Equal(HttpStatusCode.BadRequest, (await browser.PostAsync("/account/logout", null)).StatusCode);
        Assert.Contains(email, await browser.GetStringAsync("/"));
        Assert.Equal(HttpStatusCode.Redirect, (await PostForm(browser, "/", "/account/logout", [])).StatusCode);
        Assert.DoesNotContain(email, await browser.GetStringAsync("/"));

        var duplicate = await PostForm(browser, "/account/register", "/account/register", registration);
        Assert.Contains("Unable to register", await duplicate.Content.ReadAsStringAsync());
        Assert.Equal(1, await database.Users.CountAsync());

        credentials["Password"] = "Incorrect-Password-42";
        var rejected = await PostForm(browser, "/account/login", "/account/login", credentials);
        Assert.Contains("Unable to log in", await rejected.Content.ReadAsStringAsync());
        Assert.Equal(1, (await database.Users.AsNoTracking().SingleAsync()).AccessFailedCount);
        credentials["Password"] = password;
        credentials["returnUrl"] = "https://outside.example/";
        var login = await PostForm(browser, "/account/login", "/account/login", credentials);
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        Assert.Equal("/", login.Headers.Location?.OriginalString);
        Assert.Contains(email, await browser.GetStringAsync("/"));
    }

    private static async Task<HttpResponseMessage> PostForm(HttpClient browser, string page, string action,
        Dictionary<string, string> fields)
    {
        var html = await browser.GetStringAsync(page);
        var token = Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]+value=\"([^\"]+)");
        Assert.True(token.Success);
        using var body = new FormUrlEncodedContent(new Dictionary<string, string>(fields)
        {
            ["__RequestVerificationToken"] = WebUtility.HtmlDecode(token.Groups[1].Value)
        });
        return await browser.PostAsync(action, body);
    }
}
