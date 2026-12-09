using System.Security.Claims;
using Erp.Infrastructure.Tenancy;
using Erp.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Erp.Web.Controllers;

[Authorize]
public sealed class DashboardController(CompanyDirectory directory) : Controller
{
    [HttpGet("/dashboard")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var companies = directory.ForUser(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        return View(await companies.OrderBy(c => c.Name).ThenBy(c => c.Slug)
            .Select(c => new DashboardCompany(c.Name, c.Slug, c.IsOwner, c.RoleId.HasValue))
            .ToListAsync(ct));
    }
}
