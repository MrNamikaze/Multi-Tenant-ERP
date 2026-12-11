using System.Globalization;
using System.Security.Claims;
using Erp.Application.Tenancy;
using Erp.Domain.Modules.Approval;
using Erp.Domain.Modules.MasterData;
using Erp.Domain.Modules.Sales;
using Erp.Domain.Modules.Tenancy;
using Erp.Infrastructure.Persistence;
using Erp.Infrastructure.Sales;
using Erp.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace Erp.Web.Controllers;

[Authorize(Policy = CompanyPermissions.SalesRead), Route("t/{tenantSlug}/sales")]
public sealed class SalesController(ErpDbContext db, SalesService service, TenantContext tenant) : Controller
{
    private string Slug => tenant.Company!.Slug;
    private string Actor => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    [HttpGet("")]
    public async Task<IActionResult> Index(int page = 1, CancellationToken ct = default)
    {
        if (!ModelState.IsValid || page < 1 || page > int.MaxValue / 25) return BadRequest();
        var rows = await db.SalesOrders.AsNoTracking().OrderByDescending(x => x.CreatedAt).ThenBy(x => x.Id)
            .Skip((page - 1) * 25).Take(26).ToListAsync(ct);
        return View(new SalesList(rows.Take(25).ToList(), page, rows.Count > 25));
    }

    [Authorize(Policy = CompanyPermissions.SalesCreate), HttpGet("new")]
    public Task<ViewResult> Create(CancellationToken ct) => FormView(new SalesForm(), ct);

    [Authorize(Policy = CompanyPermissions.SalesCreate), HttpPost("new")]
    public async Task<IActionResult> Create(SalesForm form, CancellationToken ct)
    {
        if (form.ProductIds.Length != form.Quantities.Length || form.Prices.Length != form.ProductIds.Length)
            ModelState.AddModelError("", "Each product needs a quantity and price.");
        var items = new List<SalesItem>();
        for (int i = 0; i < Math.Min(form.ProductIds.Length, Math.Min(form.Quantities.Length, form.Prices.Length)); i++)
        {
            if (decimal.TryParse(form.Prices[i], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var price))
                items.Add(new SalesItem(form.ProductIds[i], form.Quantities[i], price));
            else ModelState.AddModelError("", "Enter a valid unit price.");
        }
        if (ModelState.IsValid)
        {
            var result = await service.CreateAsync(form.Number, form.Customer, form.Address, form.WarehouseId, items, Actor, ct);
            if (result.Id.HasValue) return RedirectToAction(nameof(Order), new { tenantSlug = Slug, id = result.Id });
            ModelState.AddModelError("", result.Error!);
        }
        return await FormView(form, ct);
    }

    private async Task<ViewResult> FormView(SalesForm form, CancellationToken ct)
    {
        form.Products = await db.Set<Product>().Where(x => x.IsActive).OrderBy(x => x.Code)
            .Select(x => new SelectListItem(x.Code + " · " + x.Name + " (" + x.BaseUnit + ")", x.Id.ToString())).ToListAsync(ct);
        form.Warehouses = await (from w in service.Warehouses join b in db.Set<Branch>() on w.BranchId equals b.Id
            orderby b.Code, w.Code select new SelectListItem(b.Code + " / " + w.Code + " · " + w.Name, w.Id.ToString())).ToListAsync(ct);
        return View("Create", form);
    }

    [HttpGet("orders/{id:guid}")]
    public Task<IActionResult> Order([FromRoute] Guid id, CancellationToken ct) => OrderView(id, new DeliveryForm(), ct);

    [Authorize(Policy = CompanyPermissions.SalesDeliver), HttpPost("orders/{id:guid}/deliveries")]
    public async Task<IActionResult> Deliver([FromRoute] Guid id, DeliveryForm form, CancellationToken ct)
    {
        if (ModelState.IsValid)
        {
            var result = await service.DeliverAsync(id, form.ProductId, form.Quantity, form.Number, Actor, ct);
            if (result.NotFound) return NotFound();
            if (result.Id.HasValue) return RedirectToAction(nameof(Order), new { tenantSlug = Slug, id });
            ModelState.AddModelError("", result.Error!);
        }
        return await OrderView(id, form, ct);
    }

    private async Task<IActionResult> OrderView(Guid id, DeliveryForm form, CancellationToken ct)
    {
        var order = await db.SalesOrders.Include(x => x.Lines).AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
        if (order is null) return NotFound();
        var warehouse = await (from w in db.Set<Warehouse>() join b in db.Set<Branch>() on w.BranchId equals b.Id
            where w.Id == order.WarehouseId select b.Code + " / " + w.Code + " · " + w.Name).SingleAsync(ct);
        var rows = await (from d in db.Deliveries
            join a in db.ApprovalRequests on d.Id equals a.Id into approvals from a in approvals.DefaultIfEmpty()
            join i in db.SalesInvoices on d.Id equals i.DeliveryId into invoices from i in invoices.DefaultIfEmpty()
            where d.OrderId == id orderby d.SubmittedAt descending
            select new { Delivery = d, Status = (ApprovalStatus?)a.Status, InvoiceId = (Guid?)i.Id, InvoiceNumber = i.Number }).ToListAsync(ct);
        var products = order.Lines.ToDictionary(x => x.ProductId);
        var deliveries = rows.Select(x => new DeliveryRow(x.Delivery, products[x.Delivery.ProductId].ProductName,
            products[x.Delivery.ProductId].Unit, x.Status switch { ApprovalStatus.Pending => "Pending approval", ApprovalStatus.Rejected => "Rejected", _ => "Posted" },
            x.InvoiceId, x.InvoiceNumber)).ToList();
        var lines = order.Lines.OrderBy(x => x.ProductName).Select(l => new SalesLineView(l,
            deliveries.Where(d => d.Delivery.ProductId == l.ProductId && d.Status == "Posted").Sum(d => d.Delivery.Quantity),
            deliveries.Where(d => d.Delivery.ProductId == l.ProductId && d.Status == "Pending approval").Sum(d => d.Delivery.Quantity))).ToList();
        return View("Order", new SalesDetail(order, warehouse, lines, deliveries, form));
    }

    [Authorize(Policy = CompanyPermissions.InvoiceIssue), HttpPost("deliveries/{id:guid}/invoice")]
    public async Task<IActionResult> IssueInvoice([FromRoute] Guid id, string number, CancellationToken ct)
    {
        if (!ModelState.IsValid || string.IsNullOrWhiteSpace(number)) return BadRequest("Enter an invoice number.");
        var result = await service.InvoiceAsync(id, number, Actor, ct);
        if (result.NotFound) return NotFound();
        if (result.Id.HasValue) return RedirectToAction(nameof(Invoice), new { tenantSlug = Slug, id = result.Id });
        var delivery = await db.Deliveries.AsNoTracking().SingleAsync(x => x.Id == id, ct);
        ModelState.AddModelError("", result.Error!);
        return await OrderView(delivery.OrderId, new DeliveryForm(), ct);
    }

    [HttpGet("invoices/{id:guid}")]
    public async Task<IActionResult> Invoice([FromRoute] Guid id, CancellationToken ct)
    {
        var detail = await (from i in db.SalesInvoices join d in db.Deliveries on i.DeliveryId equals d.Id
            join l in db.Set<SalesLine>() on new { d.OrderId, d.ProductId } equals new { l.OrderId, l.ProductId }
            join o in db.SalesOrders on d.OrderId equals o.Id where i.Id == id
            select new InvoiceDetail(i, o, l, d)).SingleOrDefaultAsync(ct);
        return detail is null ? NotFound() : View(detail);
    }
}
