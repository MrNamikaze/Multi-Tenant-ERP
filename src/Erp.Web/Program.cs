using Erp.Infrastructure.Persistence;
using Erp.Application.Tenancy;
using Erp.Domain.Modules.Tenancy;
using Erp.Infrastructure.Tenancy;
using Erp.Web.Tenancy;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

var migrate = args.Contains("--migrate");
var companyCommand = args.FirstOrDefault() is "company-create" or "company-add-member";
var builder = WebApplication.CreateBuilder(companyCommand ? [] : args.Where(arg => arg != "--migrate").ToArray());
builder.Services.AddScoped<TenantContext>();
builder.Services.AddScoped<CompanyDirectory>();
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
builder.Services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("postgres");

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
app.UseAuthentication();
app.UseMiddleware<TenantMiddleware>();
app.UseAuthorization();
app.MapStaticAssets();
app.MapControllerRoute("default", "{controller=Home}/{action=Index}/{id?}").WithStaticAssets();
app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
app.MapHealthChecks("/health/ready");
await app.RunAsync();

public partial class Program { }
