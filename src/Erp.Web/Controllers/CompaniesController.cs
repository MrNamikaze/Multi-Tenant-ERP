using System.Security.Claims;
using Erp.Application.Tenancy;
using Erp.Domain.Modules.Tenancy;
using Erp.Infrastructure.Persistence;
using Erp.Infrastructure.Tenancy;
using Erp.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Erp.Web.Controllers;

[Authorize]
public sealed class CompaniesController(CompanyDirectory directory, TenantContext context, ErpDbContext db) : Controller
{
    [HttpGet("/companies")]
    public async Task<IActionResult> Index(CancellationToken cancellationToken) =>
        View(await directory.ForUser(User.FindFirstValue(ClaimTypes.NameIdentifier)!)
            .OrderBy(x => x.Name).ThenBy(x => x.Slug).ToListAsync(cancellationToken));

    [Authorize(Policy = CompanyPermissions.ProfileRead), HttpGet("/t/{tenantSlug}")]
    public async Task<IActionResult> Profile(CancellationToken cancellationToken)
    {
        var description = await db.CompanyProfiles.Select(x => x.Description).SingleOrDefaultAsync(cancellationToken);
        return View(new CompanyProfileForm { Description = description });
    }

    [Authorize(Policy = CompanyPermissions.ProfileEdit), HttpPost("/t/{tenantSlug}")]
    public async Task<IActionResult> Profile(CompanyProfileForm form, CancellationToken cancellationToken)
    {
        var company = context.Company!;
        if (!ModelState.IsValid) return View(form);
        var profile = await db.CompanyProfiles.SingleOrDefaultAsync(cancellationToken);
        if (profile is null)
        {
            profile = new CompanyProfile(company.Id);
            db.CompanyProfiles.Add(profile);
        }
        profile.SetDescription(form.Description ?? "");
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "PK_company_profiles" })
        {
            return Conflict("The profile was created by another request. Reload before saving.");
        }
        return RedirectToAction(nameof(Profile), new { tenantSlug = company.Slug });
    }
}
