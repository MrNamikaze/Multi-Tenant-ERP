using System.Security.Claims;
using Erp.Application.Tenancy;
using Erp.Infrastructure.Tenancy;
using Erp.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Erp.Web.Tenancy;

public sealed class TenantMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext http, TenantContext context)
    {
        if (http.User.Identity?.IsAuthenticated == true && http.Request.RouteValues["tenantSlug"] is string slug)
        {
            var directory = http.RequestServices.GetRequiredService<CompanyDirectory>();
            var userId = http.User.FindFirstValue(ClaimTypes.NameIdentifier);
            var company = userId is null ? null : await directory.ForUser(userId)
                .SingleOrDefaultAsync(x => x.Slug == slug, http.RequestAborted);
            if (company is null)
            {
                http.Response.StatusCode = StatusCodes.Status404NotFound;
                return;
            }
            context.Initialize(company);
            if (!company.IsOwner && company.RoleId is Guid roleId)
            {
                var db = http.RequestServices.GetRequiredService<ErpDbContext>();
                var role = await db.CompanyRoles.AsNoTracking().SingleOrDefaultAsync(x => x.Id == roleId, http.RequestAborted);
                if (role is not null) context.ApplyRole(role);
            }
        }
        await next(http);
    }
}
