using Erp.Domain.Modules.Approval;
using Erp.Domain.Modules.Purchasing;
using Erp.Domain.Modules.Sales;
using Erp.Infrastructure.Persistence;
using Erp.Domain.Modules.Tenancy;
using Erp.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Erp.Application.Tenancy;
using Erp.Web.Operations;

namespace Erp.Web.Controllers;

[Authorize, Route("t/{tenantSlug}/reports")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ReportsController(ErpDbContext db, TenantContext tenant, DashboardCache cache) : Controller
{
    private static readonly string[] Kinds = ["sales", "purchases", "invoices", "movements"];

    private bool Period(ref DateOnly? from, ref DateOnly? to, int page)
    {
        to ??= DateOnly.FromDateTime(DateTime.UtcNow);
        from ??= DateOnly.FromDayNumber(Math.Max(0, to.Value.DayNumber - 29));
        return ModelState.IsValid && from <= to && to < DateOnly.MaxValue && page > 0 && page <= int.MaxValue / 25;
    }

    private static DateTime Start(DateOnly date) => date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);

    private static async Task<(int Count, decimal Total)> Totals(IQueryable<ReportRow> query, CancellationToken ct)
    {
        var totals = await query.GroupBy(_ => 1).Select(g => new { Count = g.Count(), Total = g.Sum(x => x.Value) })
            .SingleOrDefaultAsync(ct);
        return (totals?.Count ?? 0, totals?.Total ?? 0);
    }

    private IQueryable<ReportRow> Rows(string kind, DateTime start, DateTime end) => kind switch
    {
        "sales" => db.SalesOrders.Where(o => o.CreatedAt >= start && o.CreatedAt < end).Select(o =>
            new ReportRow { Id = o.Id, Date = o.CreatedAt, Reference = o.Number, Description = o.Customer,
                Value = o.Lines.Sum(l => l.UnitPrice * l.Quantity) }),
        "purchases" => db.PurchaseOrders.Where(o => o.IssuedAt >= start && o.IssuedAt < end).Select(o =>
            new ReportRow { Id = o.Id, Date = o.IssuedAt, Reference = o.Number, Description = "Purchase order", Value = o.Lines.Sum(l => l.UnitPrice * l.Quantity) }),
        "invoices" => from i in db.SalesInvoices
            join d in db.Deliveries on i.DeliveryId equals d.Id
            join l in db.Set<SalesLine>() on new { d.OrderId, d.ProductId } equals new { l.OrderId, l.ProductId }
            join o in db.SalesOrders on d.OrderId equals o.Id
            where i.IssuedAt >= start && i.IssuedAt < end
            select new ReportRow { Id = i.Id, Date = i.IssuedAt, Reference = i.Number, Description = o.Customer, Value = l.UnitPrice * d.Quantity },
        _ => db.StockMovements.Where(m => m.PostedAt >= start && m.PostedAt < end)
            .Select(m => new ReportRow { Id = m.Id, Date = m.PostedAt, Reference = m.Reference, Description = m.Action.ToString(), Value = m.Quantity })
    };

    [Authorize(Policy = CompanyPermissions.ReportsRead), HttpGet("")]
    public async Task<IActionResult> Index(string kind = "invoices", DateOnly? from = null, DateOnly? to = null, int page = 1, CancellationToken ct = default)
    {
        if (!Kinds.Contains(kind) || !Period(ref from, ref to, page)) return BadRequest("Choose a valid report, date range and page.");
        var query = Rows(kind, Start(from!.Value), Start(to!.Value.AddDays(1)));
        var (count, total) = kind == "movements" ? (await query.CountAsync(ct), 0m) : await Totals(query, ct);
        var rows = await query.OrderByDescending(x => x.Date).ThenBy(x => x.Id).Skip((page - 1) * 25).Take(26).ToListAsync(ct);
        return View(new ReportPage(kind, from.Value, to.Value, rows.Take(25).ToList(), page, rows.Count > 25, count, total));
    }

    [Authorize(Policy = CompanyPermissions.ReportsRead), HttpGet("dashboard")]
    public async Task<IActionResult> Dashboard(DateOnly? from = null, DateOnly? to = null, CancellationToken ct = default)
    {
        if (!Period(ref from, ref to, 1)) return BadRequest("Choose a valid date range.");
        var start = Start(from!.Value);
        var end = Start(to!.Value.AddDays(1));
        var sales = Rows("sales", start, end);
        var purchases = Rows("purchases", start, end);
        var invoices = Rows("invoices", start, end);
        return View(await cache.GetAsync(tenant.Company!.Id, from.Value, to.Value, async () =>
        {
            var salesTotals = await Totals(sales, ct);
            var purchaseTotals = await Totals(purchases, ct);
            var invoiceTotals = await Totals(invoices, ct);
            return new CompanyOverview(from.Value, to.Value,
            salesTotals.Count, salesTotals.Total,
            purchaseTotals.Count, purchaseTotals.Total,
            invoiceTotals.Count, invoiceTotals.Total,
            await db.StockMovements.CountAsync(x => x.PostedAt >= start && x.PostedAt < end, ct),
            await db.ApprovalRequests.CountAsync(x => x.Status == ApprovalStatus.Pending, ct));
        }, ct));
    }

    [Authorize(Policy = CompanyPermissions.AuditRead), HttpGet("activity")]
    public async Task<IActionResult> Activity(DateOnly? from = null, DateOnly? to = null, string? resource = null,
        string? actor = null, string? eventAction = null, int page = 1, CancellationToken ct = default)
    {
        if (!Period(ref from, ref to, page) || eventAction is not (null or "" or "Added" or "Modified" or "Deleted"))
            return BadRequest("Choose valid filters.");
        var start = Start(from!.Value);
        var end = Start(to!.Value.AddDays(1));
        var query = db.ActivityEvents.AsNoTracking().Where(x => x.OccurredAt >= start && x.OccurredAt < end);
        if (!string.IsNullOrWhiteSpace(resource)) query = query.Where(x => x.Resource == resource);
        if (!string.IsNullOrWhiteSpace(actor)) query = query.Where(x => x.ActorId == actor);
        if (!string.IsNullOrEmpty(eventAction)) query = query.Where(x => x.Action == eventAction);
        var rows = await query.OrderByDescending(x => x.OccurredAt).ThenBy(x => x.Id).Skip((page - 1) * 25).Take(26).ToListAsync(ct);
        return View(new ActivityPage(from.Value, to.Value, resource, actor, eventAction, rows.Take(25).ToList(), page, rows.Count > 25));
    }
}
