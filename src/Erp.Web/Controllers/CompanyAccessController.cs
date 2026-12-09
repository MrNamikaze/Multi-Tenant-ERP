using Erp.Application.Tenancy;
using Erp.Domain.Modules.Tenancy;
using Erp.Infrastructure.Persistence;
using Erp.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Erp.Web.Controllers;

[Authorize]
[Route("t/{tenantSlug}/access")]
public sealed class CompanyAccessController(TenantContext context, ErpDbContext db, UserManager<IdentityUser> accounts) : Controller
{
    [Authorize(Policy = CompanyPermissions.UsersRead), HttpGet("users")]
    public async Task<IActionResult> Users(CancellationToken ct)
    {
        var users = await (from membership in db.TenantMemberships
            join user in db.Users on membership.UserId equals user.Id
            where membership.TenantId == context.Company!.Id
            orderby user.Email
            select new CompanyUser(user.Id, user.Email!, membership.IsOwner, membership.IsActive, membership.RoleId))
            .ToListAsync(ct);
        return View(new CompanyUsers(users, await db.CompanyRoles.AsNoTracking().OrderBy(x => x.Name).ToListAsync(ct)));
    }

    [Authorize(Policy = CompanyPermissions.UsersManage), HttpPost("users")]
    public async Task<IActionResult> AddUser(string email, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(email)) return BadRequest("Enter a registered account email.");
        var user = await accounts.FindByEmailAsync(email.Trim());
        if (user is null) return BadRequest("Register the account before adding a member.");
        var tenantId = context.Company!.Id;
        if (!await db.TenantMemberships.AnyAsync(x => x.TenantId == tenantId && x.UserId == user.Id, ct))
        {
            db.TenantMemberships.Add(new TenantMembership(tenantId, user.Id, false));
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateException ex) when (ex.InnerException is PostgresException
                { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "PK_tenant_memberships" })
            {
                // Another request already added the same membership.
            }
        }
        return RedirectToAction(nameof(Users));
    }

    [Authorize(Policy = CompanyPermissions.UsersManage), HttpPost("users/{userId}/role")]
    public async Task<IActionResult> AssignRole(string userId, Guid? roleId, CancellationToken ct)
    {
        if (!ModelState.IsValid) return BadRequest();
        var member = await db.TenantMemberships.SingleOrDefaultAsync(x =>
            x.TenantId == context.Company!.Id && x.UserId == userId, ct);
        if (member is null) return NotFound();
        if (member.IsOwner || !member.IsActive) return BadRequest("Select an active non-owner member.");
        if (roleId.HasValue && !await db.CompanyRoles.AnyAsync(x => x.Id == roleId, ct)) return NotFound();
        member.AssignRole(roleId);
        await db.SaveChangesAsync(ct);
        return RedirectToAction(nameof(Users));
    }

    [Authorize(Policy = CompanyPermissions.RolesManage), HttpGet("roles/new")]
    public IActionResult NewRole() => View("Role", new RoleForm());

    [Authorize(Policy = CompanyPermissions.RolesManage), HttpGet("roles/{roleId:guid}")]
    public async Task<IActionResult> EditRole(Guid roleId, CancellationToken ct)
    {
        var role = await db.CompanyRoles.SingleOrDefaultAsync(x => x.Id == roleId, ct);
        return role is null ? NotFound() : View("Role", new RoleForm { Name = role.Name, Permissions = role.Permissions });
    }

    [Authorize(Policy = CompanyPermissions.RolesManage), HttpPost("roles/new")]
    [HttpPost("roles/{roleId:guid}")]
    public async Task<IActionResult> SaveRole([FromRoute] Guid? roleId, RoleForm form, CancellationToken ct)
    {
        var role = roleId.HasValue ? await db.CompanyRoles.SingleOrDefaultAsync(x => x.Id == roleId, ct)
            : new CompanyRole(context.Company!.Id);
        if (role is null) return NotFound();
        if (!ModelState.IsValid) return View("Role", form);
        try { role.Configure(form.Name, form.Permissions); }
        catch (ArgumentException ex)
        {
            ModelState.AddModelError("", ex.Message);
            return View("Role", form);
        }
        if (!roleId.HasValue) db.CompanyRoles.Add(role);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "ux_company_roles_name" })
        {
            ModelState.AddModelError(nameof(form.Name), "A role with this name already exists.");
            return View("Role", form);
        }
        return RedirectToAction(nameof(Users));
    }
}
