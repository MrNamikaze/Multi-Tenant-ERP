using System.Security.Claims;
using Erp.Application.Inventory;
using Erp.Application.Tenancy;
using Erp.Domain.Modules.Inventory;
using Erp.Domain.Modules.MasterData;
using Erp.Domain.Modules.Tenancy;
using Erp.Infrastructure.Inventory;
using Erp.Infrastructure.Persistence;
using Erp.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace Erp.Web.Controllers;

[Authorize(Policy = CompanyPermissions.InventoryRead)]
[Route("t/{tenantSlug}/inventory")]
public sealed class InventoryController(ErpDbContext db, StockPostingService posting, TenantContext tenant) : Controller
{
    private const int PageSize = 25;
    private static readonly IReadOnlyDictionary<string, StockAction> Actions = new Dictionary<string, StockAction>
    {
        ["stock-in"] = StockAction.In, ["stock-out"] = StockAction.Out, ["stock-transfer"] = StockAction.Transfer
    };

    private IQueryable<WarehouseOption> Warehouses =>
        from w in db.Set<Warehouse>()
        join b in db.Set<Branch>() on w.BranchId equals b.Id
        select new WarehouseOption { Id = w.Id, Label = b.Code + " / " + w.Code + " · " + w.Name, Active = w.IsActive && b.IsActive };

    private sealed class WarehouseOption
    {
        public Guid Id { get; init; }
        public required string Label { get; init; }
        public bool Active { get; init; }
    }

    [HttpGet("")]
    public async Task<IActionResult> Index(int balancePage = 1, int historyPage = 1, CancellationToken ct = default)
    {
        if (!ModelState.IsValid || balancePage < 1 || historyPage < 1 || Math.Max(balancePage, historyPage) > int.MaxValue / PageSize)
            return BadRequest();
        var balances = await (from s in db.StockBalances
            join p in db.Set<Product>() on s.ProductId equals p.Id
            join w in Warehouses on s.WarehouseId equals w.Id
            orderby p.Code, w.Label, w.Id
            select new BalanceRow(p.Code + " · " + p.Name, p.BaseUnit, w.Label, s.OnHand))
            .Skip((balancePage - 1) * PageSize).Take(PageSize + 1).ToListAsync(ct);
        var movements = await (from m in db.StockMovements
            join p in db.Set<Product>() on m.ProductId equals p.Id
            join src in Warehouses on m.SourceId equals src.Id into sources
            from src in sources.DefaultIfEmpty()
            join dst in Warehouses on m.DestinationId equals dst.Id into destinations
            from dst in destinations.DefaultIfEmpty()
            orderby m.PostedAt descending, m.Id descending
            select new MovementRow(m.PostedAt, m.Action, p.Code + " · " + p.Name, p.BaseUnit,
                src.Label, dst.Label, m.Quantity, m.Reference))
            .Skip((historyPage - 1) * PageSize).Take(PageSize + 1).ToListAsync(ct);
        return View(new InventoryOverview(balances.Take(PageSize).ToList(), movements.Take(PageSize).ToList(),
            balancePage, historyPage, balances.Count > PageSize, movements.Count > PageSize));
    }

    [Authorize(Policy = CompanyPermissions.InventoryPost), HttpGet("{kind}")]
    public async Task<IActionResult> Movement([FromRoute] string kind, CancellationToken ct)
    {
        if (!Actions.TryGetValue(kind, out var action)) return NotFound();
        return await FormView(new StockForm { RequestId = Guid.NewGuid() }, action, ct);
    }

    [Authorize(Policy = CompanyPermissions.InventoryPost), HttpPost("{kind}")]
    public async Task<IActionResult> Post([FromRoute] string kind, StockForm form, CancellationToken ct)
    {
        if (!Actions.TryGetValue(kind, out var action)) return NotFound();
        if (ModelState.IsValid)
        {
            var command = new PostStock(form.RequestId, action, form.ProductId!.Value, form.SourceId, form.DestinationId,
                form.Quantity!.Value, form.Reference);
            var error = await posting.PostAsync(command, User.FindFirstValue(ClaimTypes.NameIdentifier)!, ct);
            if (error is null)
            {
                if (await db.ApprovalRequests.AnyAsync(x => x.Id == command.RequestId, ct))
                    return RedirectToAction("Detail", "Approvals", new { tenantSlug = tenant.Company!.Slug, id = command.RequestId });
                return RedirectToAction(nameof(Index), new { tenantSlug = tenant.Company!.Slug });
            }
            ModelState.AddModelError("", error);
        }
        return await FormView(form, action, ct);
    }

    private async Task<ViewResult> FormView(StockForm form, StockAction action, CancellationToken ct)
    {
        form.Action = action;
        form.Products = await db.Set<Product>().Where(p => p.IsActive).OrderBy(p => p.Code)
            .Select(p => new SelectListItem(p.Code + " · " + p.Name + " (" + p.BaseUnit + ")", p.Id.ToString())).ToListAsync(ct);
        form.Warehouses = await Warehouses.Where(w => w.Active).OrderBy(w => w.Label)
            .Select(w => new SelectListItem(w.Label, w.Id.ToString())).ToListAsync(ct);
        return View("Movement", form);
    }
}
