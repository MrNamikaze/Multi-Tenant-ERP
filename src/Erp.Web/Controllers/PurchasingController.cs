using System.Security.Claims;
using System.Globalization;
using Erp.Application.Purchasing;
using Erp.Application.Tenancy;
using Erp.Domain.Modules.Approval;
using Erp.Domain.Modules.MasterData;
using Erp.Domain.Modules.Tenancy;
using Erp.Infrastructure.Persistence;
using Erp.Infrastructure.Purchasing;
using Erp.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace Erp.Web.Controllers;

[Authorize(Policy = CompanyPermissions.PurchaseRead), Route("t/{tenantSlug}/purchasing")]
public sealed class PurchasingController(ErpDbContext db, TenantContext tenant, PurchasingService service) : Controller
{
    private string Actor => User.FindFirstValue(ClaimTypes.NameIdentifier)!;
    private string Slug => tenant.Company!.Slug;

    [HttpGet("")]
    public async Task<IActionResult> Index(int page = 1, CancellationToken ct = default)
    {
        if (!ModelState.IsValid || page < 1 || page > int.MaxValue / 25) return BadRequest();
        var rows = await (from r in db.PurchaseRequests join o in db.PurchaseOrders on r.Id equals o.RequestId into orders
            from o in orders.DefaultIfEmpty() orderby r.SubmittedAt descending, r.Id
            select new PurchaseSummary(r.Id, r.Number, r.Purpose, r.SubmittedAt, (Guid?)o.Id, o.Number))
            .Skip((page - 1) * 25).Take(26).ToListAsync(ct);
        return View(new PurchaseList(rows.Take(25).ToList(), page, rows.Count > 25));
    }

    [Authorize(Policy = CompanyPermissions.PurchaseRequest), HttpGet("requests/new")]
    public Task<ViewResult> NewRequest(CancellationToken ct) => RequestView(new RequestForm(), ct);

    [Authorize(Policy = CompanyPermissions.PurchaseRequest), HttpPost("requests/new")]
    public async Task<IActionResult> Submit(RequestForm form, CancellationToken ct)
    {
        if (form.ProductIds.Length != form.Quantities.Length) ModelState.AddModelError("", "Each product needs a quantity.");
        if (ModelState.IsValid)
        {
            var result = await service.RequestAsync(form.Number, form.Purpose, form.ProductIds.Zip(form.Quantities,
                (id, quantity) => new RequestedItem(id, quantity)).ToArray(), Actor, ct);
            if (result.Id.HasValue) return RedirectToAction(nameof(Requisition), new { tenantSlug = Slug, id = result.Id });
            ModelState.AddModelError("", result.Error!);
        }
        return await RequestView(form, ct);
    }

    private async Task<ViewResult> RequestView(RequestForm form, CancellationToken ct)
    {
        form.Products = await db.Set<Product>().Where(p => p.IsActive).OrderBy(p => p.Code)
            .Select(p => new SelectListItem(p.Code + " · " + p.Name + " (" + p.BaseUnit + ")", p.Id.ToString())).ToListAsync(ct);
        return View("NewRequest", form);
    }

    [HttpGet("requests/{id:guid}")]
    public Task<IActionResult> Requisition([FromRoute] Guid id, CancellationToken ct) => RequestDetailView(id, new OrderForm(), ct);

    private async Task<IActionResult> RequestDetailView(Guid id, OrderForm form, CancellationToken ct)
    {
        var request = await db.PurchaseRequests.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
        if (request is null) return NotFound();
        var items = await (from l in db.Set<Erp.Domain.Modules.Purchasing.RequestLine>() join p in db.Set<Product>() on l.ProductId equals p.Id
            where l.RequestId == id orderby p.Code select new RequestItemView(p.Id, p.Code + " · " + p.Name, l.Unit, l.Quantity)).ToListAsync(ct);
        var order = await db.PurchaseOrders.AsNoTracking().SingleOrDefaultAsync(x => x.RequestId == id, ct);
        List<SelectListItem> suppliers = [], warehouses = [];
        if (order is null && tenant.Allows(CompanyPermissions.PurchaseOrder))
        {
            suppliers = await db.Set<Supplier>().Where(s => s.IsActive).OrderBy(s => s.Name)
                .Select(s => new SelectListItem(s.Code + " · " + s.Name, s.Id.ToString())).ToListAsync(ct);
            warehouses = await (from w in service.ActiveWarehouses join b in db.Set<Branch>() on w.BranchId equals b.Id
                orderby b.Code, w.Code select new SelectListItem(b.Code + " / " + w.Code + " · " + w.Name, w.Id.ToString())).ToListAsync(ct);
        }
        return View("Requisition", new RequestDetail(request, items, order, suppliers, warehouses, form));
    }

    [Authorize(Policy = CompanyPermissions.PurchaseOrder), HttpPost("requests/{id:guid}/order")]
    public async Task<IActionResult> Issue([FromRoute] Guid id, OrderForm form, CancellationToken ct)
    {
        if (form.ProductIds.Length != form.Prices.Length) ModelState.AddModelError("", "Each line needs a price.");
        var prices = new List<PricedItem>();
        for (int i = 0; i < Math.Min(form.ProductIds.Length, form.Prices.Length); i++)
        {
            // HTML number inputs submit decimal points regardless of the server culture.
            if (decimal.TryParse(form.Prices[i], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var price))
                prices.Add(new PricedItem(form.ProductIds[i], price));
            else
                ModelState.AddModelError("", "Enter a valid unit price for each product.");
        }
        if (ModelState.IsValid)
        {
            var result = await service.OrderAsync(id, form.Number, form.SupplierId, form.WarehouseId,
                prices, Actor, ct);
            if (result.Status == 404) return NotFound();
            if (result.Id.HasValue) return RedirectToAction(nameof(Order), new { tenantSlug = Slug, id = result.Id });
            ModelState.AddModelError("", result.Error!);
        }
        return await RequestDetailView(id, form, ct);
    }

    [HttpGet("orders/{id:guid}")]
    public Task<IActionResult> Order([FromRoute] Guid id, CancellationToken ct) => OrderView(id, new ReceiptForm(), ct);

    [Authorize(Policy = CompanyPermissions.PurchaseReceive), HttpPost("orders/{id:guid}/receipts")]
    public async Task<IActionResult> Receive([FromRoute] Guid id, ReceiptForm form, CancellationToken ct)
    {
        if (ModelState.IsValid)
        {
            var result = await service.ReceiveAsync(id, form.ProductId, form.Quantity, form.Number, Actor, ct);
            if (result.Status == 404) return NotFound();
            if (result.Id.HasValue) return RedirectToAction(nameof(Order), new { tenantSlug = Slug, id });
            ModelState.AddModelError("", result.Error!);
        }
        return await OrderView(id, form, ct);
    }

    private async Task<IActionResult> OrderView(Guid id, ReceiptForm form, CancellationToken ct)
    {
        var detail = await (from o in db.PurchaseOrders.AsNoTracking()
            join r in db.PurchaseRequests on o.RequestId equals r.Id
            join s in db.Set<Supplier>() on o.SupplierId equals s.Id
            join w in db.Set<Warehouse>() on o.WarehouseId equals w.Id
            join b in db.Set<Branch>() on w.BranchId equals b.Id where o.Id == id
            select new { Order = o, Request = r.Number, Supplier = s.Code + " · " + s.Name, Warehouse = b.Code + " / " + w.Code + " · " + w.Name })
            .SingleOrDefaultAsync(ct);
        if (detail is null) return NotFound();
        var lines = await (from l in db.Set<Erp.Domain.Modules.Purchasing.OrderLine>() join p in db.Set<Product>() on l.ProductId equals p.Id
            where l.OrderId == id orderby p.Code select new { Line = l, Name = p.Code + " · " + p.Name }).ToListAsync(ct);
        var receipts = await (from gr in db.GoodsReceipts
            join a in db.ApprovalRequests on gr.Id equals a.Id into approvals from a in approvals.DefaultIfEmpty()
            where gr.OrderId == id orderby gr.SubmittedAt descending
            select new { Receipt = gr, Status = (ApprovalStatus?)a.Status }).ToListAsync(ct);
        var products = lines.ToDictionary(x => x.Line.ProductId);
        var history = receipts.Select(x => new ReceiptView(x.Receipt.Id, x.Receipt.Number, x.Receipt.ProductId,
            products[x.Receipt.ProductId].Name, products[x.Receipt.ProductId].Line.Unit, x.Receipt.Quantity,
            x.Status switch { ApprovalStatus.Pending => "Pending approval", ApprovalStatus.Rejected => "Rejected", _ => "Posted" }, x.Receipt.SubmittedAt)).ToList();
        var byProduct = history.ToLookup(x => x.ProductId);
        var items = lines.Select(x => new OrderItemView(x.Line.ProductId, x.Name, x.Line.Unit, x.Line.Quantity, x.Line.UnitPrice,
            byProduct[x.Line.ProductId].Where(g => g.Status == "Posted").Sum(g => g.Quantity),
            byProduct[x.Line.ProductId].Where(g => g.Status == "Pending approval").Sum(g => g.Quantity))).ToList();
        return View("Order", new OrderDetail(detail.Order, detail.Request, detail.Supplier, detail.Warehouse, items, history, form));
    }
}
