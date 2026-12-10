using Erp.Application.Tenancy;
using Erp.Domain.Modules.MasterData;
using Erp.Infrastructure.Persistence;
using Erp.Web.Models;
using Microsoft.AspNetCore.Mvc;

namespace Erp.Web.Controllers;

[Route("t/{tenantSlug}/master/suppliers")]
public sealed class SuppliersController(ErpDbContext db, TenantContext tenant)
    : MasterDataController<Supplier, SupplierForm>(db, tenant)
{
    protected override string ItemName => "Supplier";
    protected override Supplier NewRecord(Guid tenantId) => new(tenantId);
    protected override void ReadFields(Supplier record, SupplierForm form) => form.ContactEmail = record.ContactEmail;
    protected override void WriteFields(Supplier record, SupplierForm form) => record.ContactEmail = form.ContactEmail?.Trim();
}
