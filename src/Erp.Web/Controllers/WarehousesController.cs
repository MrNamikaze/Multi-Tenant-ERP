using Erp.Application.Tenancy;
using Erp.Domain.Modules.MasterData;
using Erp.Infrastructure.Persistence;
using Erp.Web.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace Erp.Web.Controllers;

[Route("t/{tenantSlug}/master/warehouses")]
public sealed class WarehousesController(ErpDbContext db, TenantContext tenant)
    : MasterDataController<Warehouse, WarehouseForm>(db, tenant)
{
    protected override string ItemName => "Warehouse";
    protected override Warehouse NewRecord(Guid tenantId) => new(tenantId);
    protected override void ReadFields(Warehouse record, WarehouseForm form) => form.BranchId = record.BranchId;
    protected override void WriteFields(Warehouse record, WarehouseForm form) => record.BranchId = form.BranchId!.Value;

    protected override async Task PrepareForm(WarehouseForm form, Warehouse? existing, CancellationToken ct)
    {
        var currentBranchId = existing?.BranchId;
        var branches = await Database.Set<Branch>().AsNoTracking()
            .Where(x => x.IsActive || x.Id == currentBranchId)
            .OrderBy(x => x.Name).ThenBy(x => x.Code)
            .Select(x => new { x.Id, x.Name, x.Code, x.IsActive }).ToListAsync(ct);
        form.Branches = branches.Select(x => new SelectListItem(
            $"{x.Name} ({x.Code}){(x.IsActive ? "" : " · inactive")}", x.Id.ToString()));
        if (form.BranchId.HasValue && branches.All(x => x.Id != form.BranchId.Value))
            ModelState.AddModelError(nameof(form.BranchId), "Select an available branch from this company.");
    }
}
