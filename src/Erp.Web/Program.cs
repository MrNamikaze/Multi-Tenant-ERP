using Erp.Infrastructure.Persistence;
using Erp.Application.Tenancy;
using Erp.Domain.Modules.Tenancy;
using Erp.Infrastructure.Tenancy;
using Erp.Web.Tenancy;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Erp.Web.Operations;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;

var migrate = args.Contains("--migrate");
var companyCommand = args.FirstOrDefault() is "company-create" or "company-add-member";
var builder = WebApplication.CreateBuilder(companyCommand ? [] : args.Where(arg => arg != "--migrate").ToArray());
builder.Logging.AddJsonConsole(options => options.IncludeScopes = true);
var redis = builder.Configuration.GetConnectionString("Redis");
if (string.IsNullOrWhiteSpace(redis)) builder.Services.AddDistributedMemoryCache();
else builder.Services.AddStackExchangeRedisCache(options =>
{
    options.Configuration = redis;
    options.InstanceName = "erp:";
});
builder.Services.AddSingleton<DashboardCache>();
if (!migrate && !companyCommand) builder.Services.AddHostedService<DependencyMonitor>();
builder.Services.AddOpenTelemetry().ConfigureResource(r => r.AddService("erp-web"))
    .WithMetrics(metrics =>
    {
        metrics.AddMeter("Microsoft.AspNetCore.Hosting", "Microsoft.AspNetCore.Server.Kestrel", "System.Runtime", DashboardCache.MeterName);
        if (!string.IsNullOrWhiteSpace(builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"])) metrics.AddOtlpExporter();
    });
builder.Services.AddScoped<TenantContext>();
builder.Services.AddScoped<AuditActor>();
builder.Services.AddScoped<CompanyDirectory>();
builder.Services.AddScoped<Erp.Infrastructure.Sales.SalesService>();
builder.Services.AddScoped<Erp.Infrastructure.Purchasing.PurchasingService>();
builder.Services.AddScoped<Erp.Infrastructure.Approval.ApprovalEngine>();
builder.Services.AddScoped<Erp.Infrastructure.Inventory.StockPostingService>();
builder.Services.AddAuthorization(options =>
{
    foreach (var permission in CompanyPermissions.All)
        options.AddPolicy(permission, policy => policy.RequireAuthenticatedUser().RequireAssertion(check =>
            check.Resource is HttpContext http && http.RequestServices.GetRequiredService<TenantContext>().Allows(permission)));
});
builder.Services.AddControllersWithViews(options =>
    options.Filters.Add(new AutoValidateAntiforgeryTokenAttribute()));
builder.Services.AddAuthentication(IdentityConstants.ApplicationScheme).AddIdentityCookies();
builder.Services.AddIdentityCore<IdentityUser>(options =>
{
    options.User.RequireUniqueEmail = true;
    options.Password.RequiredLength = 12;
}).AddEntityFrameworkStores<ErpDbContext>().AddSignInManager();
builder.Services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/account/login";
    options.Events.OnRedirectToAccessDenied = redirect =>
    {
        redirect.Response.StatusCode = StatusCodes.Status403Forbidden;
        return Task.CompletedTask;
    };
    options.Cookie.HttpOnly = true;
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    options.Cookie.SameSite = SameSiteMode.Lax;
});
builder.Services.AddDbContext<ErpDbContext>((services, options) =>
{
    var configuration = services.GetRequiredService<IConfiguration>();
    var connection = configuration.GetConnectionString("Erp")
        ?? throw new InvalidOperationException("Configure ConnectionStrings:Erp.");
    options.UseNpgsql(connection);
});
builder.Services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("postgres", tags: ["ready"])
    .AddCheck<CacheHealthCheck>("cache", tags: ["dependencies"]);

var app = builder.Build();
if (companyCommand)
{
    await using var scope = app.Services.CreateAsyncScope();
    await CompanyCommand.RunAsync(scope.ServiceProvider, args);
    return;
}
if (migrate)
{
    await using var scope = app.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<ErpDbContext>().Database.MigrateAsync();
    return;
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseRouting();
app.UseMiddleware<RequestTimingMiddleware>();
app.UseAuthentication();
app.Use(async (http, next) =>
{
    http.RequestServices.GetRequiredService<AuditActor>().Id =
        http.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value ?? "anonymous";
    await next(http);
});
app.UseMiddleware<TenantMiddleware>();
app.UseAuthorization();
app.MapStaticAssets();
app.MapControllerRoute("default", "{controller=Home}/{action=Index}/{id?}").WithStaticAssets();
app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = r => r.Tags.Contains("ready") });
app.MapHealthChecks("/health/dependencies");
await app.RunAsync();

public partial class Program { }
