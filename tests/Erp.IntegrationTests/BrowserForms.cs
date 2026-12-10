using Microsoft.AspNetCore.Mvc.Testing;
using System.Net;
using System.Text.RegularExpressions;

namespace Erp.IntegrationTests;

internal static class BrowserForms
{
    internal static async Task<HttpResponseMessage> PostForm(HttpClient browser, string page, string action,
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

    internal static async Task<HttpClient> Register(WebApplicationFactory<Program> host, string email)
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
