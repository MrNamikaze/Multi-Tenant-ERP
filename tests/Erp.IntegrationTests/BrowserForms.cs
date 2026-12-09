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
}

