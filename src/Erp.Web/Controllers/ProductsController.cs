using Erp.Application.Tenancy;
using Erp.Domain.Modules.MasterData;
using Erp.Infrastructure.Persistence;
using Erp.Web.Models;
using Microsoft.AspNetCore.Mvc;

namespace Erp.Web.Controllers;

[Route("t/{tenantSlug}/master/products")]
public sealed class ProductsController(ErpDbContext db, TenantContext tenant)
    : MasterDataController<Product, ProductForm>(db, tenant)
{
    protected override string ItemName => "Product";
    protected override Product NewRecord(Guid tenantId) => new(tenantId);
    protected override void ReadFields(Product record, ProductForm form) => form.BaseUnit = record.BaseUnit;
    protected override void WriteFields(Product record, ProductForm form) => record.BaseUnit = form.BaseUnit.Trim();
}
