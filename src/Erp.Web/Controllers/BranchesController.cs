using Erp.Application.Tenancy;
using Erp.Domain.Modules.MasterData;
using Erp.Infrastructure.Persistence;
using Erp.Web.Models;
using Microsoft.AspNetCore.Mvc;

namespace Erp.Web.Controllers;

[Route("t/{tenantSlug}/master/branches")]
public sealed class BranchesController(ErpDbContext db, TenantContext tenant)
    : MasterDataController<Branch, BranchForm>(db, tenant)
{
    protected override string ItemName => "Branch";
    protected override Branch NewRecord(Guid tenantId) => new(tenantId);
    protected override void ReadFields(Branch record, BranchForm form) => form.Address = record.Address;
    protected override void WriteFields(Branch record, BranchForm form) => record.Address = form.Address?.Trim();
}
