using System.Security.Claims;
using Erp.Application.Tenancy;
using Erp.Domain.Modules.Approval;
using Erp.Domain.Modules.Inventory;
using Erp.Domain.Modules.MasterData;
using Erp.Domain.Modules.Tenancy;
using Erp.Infrastructure.Approval;
using Erp.Infrastructure.Persistence;
using Erp.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Erp.Web.Controllers;

[Authorize, Route("t/{tenantSlug}/approvals")]
public sealed class ApprovalsController(ErpDbContext db, ApprovalEngine engine, TenantContext tenant) : Controller
{
    private string Actor => User.FindFirstValue(ClaimTypes.NameIdentifier)!;
    [HttpGet("")]
    public async Task<IActionResult> Index(int page = 1, CancellationToken ct = default)
    {
        if (!ModelState.IsValid || page < 1 || page > int.MaxValue / 25) return BadRequest();
        var rows = await engine.VisibleTo(Actor).AsNoTracking().OrderByDescending(x => x.SubmittedAt).ThenBy(x => x.Id)
            .Skip((page - 1) * 25).Take(26).ToListAsync(ct);
        return View(new ApprovalList(rows.Take(25).ToArray(), page, rows.Count > 25));
    }

    [Authorize(Policy = CompanyPermissions.ConfigureWorkflow), HttpGet("workflows/{movement}")]
    public async Task<IActionResult> Workflow(StockAction movement, CancellationToken ct)
    {
        if (!ModelState.IsValid || !Enum.IsDefined(movement)) return NotFound();
        var rule = await db.Workflows.Where(x => x.Action == movement).OrderByDescending(x => x.Version).FirstOrDefaultAsync(ct);
        var form = new WorkflowForm();
        if (rule is not null)
        {
            var ids = rule.Approvers;
            var names = await db.Users.Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Email, ct);
            form = new WorkflowForm { Version = rule.Version, Enabled = rule.Enabled, MinimumQuantity = rule.MinimumQuantity,
                Emails = string.Join(Environment.NewLine, ids.Select(id => names.GetValueOrDefault(id) ?? id)) };
        }
        return View(form);
    }

    [Authorize(Policy = CompanyPermissions.ConfigureWorkflow), HttpPost("workflows/{movement}")]
    public async Task<IActionResult> Publish([FromRoute] StockAction movement, WorkflowForm form, CancellationToken ct)
    {
        if (!ModelState.IsValid) return View("Workflow", form);
        var error = await engine.PublishAsync(movement, form.Version, form.Enabled, form.MinimumQuantity, form.Emails ?? "", Actor, ct);
        if (error is null) return RedirectToAction(nameof(Workflow), new { tenantSlug = tenant.Company!.Slug, movement });
        ModelState.AddModelError("", error);
        return View("Workflow", form);
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Detail([FromRoute] Guid id, CancellationToken ct)
    {
        var request = await engine.VisibleTo(Actor).AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
        if (request is null) return NotFound();
        var rule = await db.Workflows.SingleAsync(x => x.Action == request.Action && x.Version == request.Version, ct);
        var ids = rule.Approvers.Append(request.RequesterId).ToArray();
        var names = await db.Users.Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Email, ct);
        var decisions = await db.Decisions.Where(x => x.RequestId == id).ToDictionaryAsync(x => x.Step, ct);
        var steps = rule.Approvers.Select((user, i) => new ApprovalStep(i + 1, names.GetValueOrDefault(user) ?? user, decisions.GetValueOrDefault(i + 1))).ToArray();
        var product = await db.Set<Product>().Where(x => x.Id == request.ProductId).Select(x => x.Code + " · " + x.Name).SingleAsync(ct);
        var locations = await (from w in db.Set<Warehouse>() join b in db.Set<Branch>() on w.BranchId equals b.Id
            where w.Id == request.SourceId || w.Id == request.DestinationId
            select new { w.Id, Label = b.Code + " / " + w.Code + " · " + w.Name }).ToDictionaryAsync(x => x.Id, x => x.Label, ct);
        var canDecide = request.Status == ApprovalStatus.Pending && tenant.Allows(CompanyPermissions.Decide)
            && request.RequesterId != Actor && rule.Approvers[request.Step - 1] == Actor;
        return View(new ApprovalDetails(request, product, locations.GetValueOrDefault(request.SourceId ?? Guid.Empty),
            locations.GetValueOrDefault(request.DestinationId ?? Guid.Empty), names.GetValueOrDefault(request.RequesterId) ?? request.RequesterId, steps, canDecide));
    }

    [Authorize(Policy = CompanyPermissions.Decide), HttpPost("{id:guid}/decision")]
    public async Task<IActionResult> Decision([FromRoute] Guid id, int step, string outcome, string? comment, CancellationToken ct)
    {
        if (!ModelState.IsValid || outcome is not ("approve" or "reject")) return BadRequest();
        var result = await engine.DecideAsync(id, step, Actor, outcome == "approve", comment ?? "", ct);
        return result.Status == 200 ? RedirectToAction(nameof(Detail), new { tenantSlug = tenant.Company!.Slug, id })
            : StatusCode(result.Status, result.Error);
    }
}
