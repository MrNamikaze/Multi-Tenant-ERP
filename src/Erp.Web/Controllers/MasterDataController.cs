using Erp.Application.Tenancy;
using Erp.Domain.Modules.MasterData;
using Erp.Domain.Modules.Tenancy;
using Erp.Infrastructure.Persistence;
using Erp.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Erp.Web.Controllers;

[Authorize(Policy = CompanyPermissions.MasterRead)]
public abstract class MasterDataController<T, TForm>(ErpDbContext db, TenantContext tenant) : Controller
    where T : MasterRecord where TForm : MasterDataForm, new()
{
    protected ErpDbContext Database => db;
    protected abstract string ItemName { get; }
    protected abstract T NewRecord(Guid tenantId);
    protected abstract void ReadFields(T record, TForm form);
    protected abstract void WriteFields(T record, TForm form);
    protected virtual Task PrepareForm(TForm form, T? existing, CancellationToken ct) => Task.CompletedTask;

    [HttpGet("")]
    public async Task<IActionResult> Index(string? search, string status = "all", string sort = "name", int page = 1,
        CancellationToken ct = default)
    {
        const int size = 25;
        if (!ModelState.IsValid || page < 1 || page > int.MaxValue / size || status is not ("all" or "active" or "inactive")
            || sort is not ("code" or "name")) return BadRequest();
        var query = db.Set<T>().AsNoTracking();
        search = search?.Trim();
        if (!string.IsNullOrEmpty(search))
        {
            var term = search.ToUpperInvariant();
            query = query.Where(x => x.Code.Contains(term) || x.Name.ToUpper().Contains(term));
        }
        if (status != "all") query = query.Where(x => x.IsActive == (status == "active"));
        var ordered = sort == "code" ? query.OrderBy(x => x.Code) : query.OrderBy(x => x.Name);
        var rows = await ordered.ThenBy(x => x.Id).Skip((page - 1) * size).Take(size + 1)
            .Select(x => new MasterRow(x.Id, x.Code, x.Name, x.IsActive)).ToListAsync(ct);
        ViewData["Item"] = ItemName;
        return View("~/Views/MasterData/Index.cshtml", new MasterList(rows.Take(size).ToArray(),
            search, status, sort, page, rows.Count > size));
    }

    [HttpGet("new"), Authorize(Policy = CompanyPermissions.MasterManage)]
    public async Task<IActionResult> Create(CancellationToken ct)
    {
        var form = new TForm();
        await PrepareForm(form, null, ct);
        return FormView(form);
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Detail([FromRoute] Guid id, CancellationToken ct)
    {
        var record = await db.Set<T>().AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
        if (record is null) return NotFound();
        var form = new TForm { Code = record.Code, Name = record.Name, IsActive = record.IsActive };
        ReadFields(record, form);
        await PrepareForm(form, record, ct);
        return FormView(form);
    }

    [HttpPost("new"), HttpPost("{id:guid}"), Authorize(Policy = CompanyPermissions.MasterManage)]
    public async Task<IActionResult> Save([FromRoute] Guid? id, TForm form, CancellationToken ct)
    {
        var record = id.HasValue ? await db.Set<T>().SingleOrDefaultAsync(x => x.Id == id, ct) : null;
        if (id.HasValue && record is null) return NotFound();
        await PrepareForm(form, record, ct);
        if (!ModelState.IsValid) return FormView(form);
        record ??= NewRecord(tenant.Company!.Id);
        record.Update(form.Code, form.Name, form.IsActive);
        WriteFields(record, form);
        if (!id.HasValue) db.Add(record);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            ModelState.AddModelError(nameof(form.Code), "This code is already in use.");
            return FormView(form);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { ConstraintName: "ck_stock_unit_locked" })
        {
            ModelState.AddModelError(nameof(ProductForm.BaseUnit), "The base unit is fixed after the first stock movement.");
            return FormView(form);
        }
        return RedirectToAction(nameof(Index), new { tenantSlug = tenant.Company!.Slug });
    }

    private ViewResult FormView(TForm form)
    {
        ViewData["Item"] = ItemName;
        return View("~/Views/MasterData/Form.cshtml", form);
    }
}

