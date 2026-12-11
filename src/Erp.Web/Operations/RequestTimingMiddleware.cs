using System.Diagnostics;
using Microsoft.AspNetCore.Routing;

namespace Erp.Web.Operations;

public sealed class RequestTimingMiddleware(RequestDelegate next, ILogger<RequestTimingMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext http)
    {
        var watch = Stopwatch.StartNew();
        var failed = false;
        try { await next(http); }
        catch { failed = true; throw; }
        finally
        {
            var route = (http.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText ?? "unmatched";
            logger.LogInformation("HTTP {Method} {Route} returned {StatusCode} in {ElapsedMs} ms; trace {TraceId}",
                http.Request.Method, route, failed ? 500 : http.Response.StatusCode,
                watch.Elapsed.TotalMilliseconds, Activity.Current?.TraceId.ToString() ?? http.TraceIdentifier);
        }
    }
}
