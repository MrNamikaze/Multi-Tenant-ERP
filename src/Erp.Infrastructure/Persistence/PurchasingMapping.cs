using Erp.Domain.Modules.MasterData;
using Erp.Domain.Modules.Purchasing;
using Erp.Domain.Modules.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Erp.Infrastructure.Persistence;

public sealed partial class ErpDbContext
{
    public DbSet<PurchaseRequest> PurchaseRequests => Set<PurchaseRequest>();
    public DbSet<PurchaseOrder> PurchaseOrders => Set<PurchaseOrder>();
    public DbSet<GoodsReceipt> GoodsReceipts => Set<GoodsReceipt>();

    private void MapPurchasing(ModelBuilder model)
    {
        var pr = model.Entity<PurchaseRequest>();
        pr.ToTable("purchase_requests");
        pr.HasKey(x => new { x.TenantId, x.Id });
        pr.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId);
        pr.HasIndex(x => new { x.TenantId, x.Number }).IsUnique();
        pr.Property(x => x.Number).HasMaxLength(40);
        pr.Property(x => x.Purpose).HasMaxLength(300);
        pr.HasQueryFilter(x => x.TenantId == CurrentTenantId);

        var line = model.Entity<RequestLine>();
        line.ToTable("purchase_request_lines", t => t.HasCheckConstraint("ck_pr_quantity", "\"Quantity\" > 0"));
        line.HasKey(x => new { x.TenantId, x.RequestId, x.ProductId });
        line.HasOne<PurchaseRequest>().WithMany(x => x.Lines).HasForeignKey(x => new { x.TenantId, x.RequestId });
        line.HasOne<Product>().WithMany().HasForeignKey(x => new { x.TenantId, x.ProductId }).OnDelete(DeleteBehavior.Restrict);
        line.Property(x => x.Unit).HasMaxLength(24);
        line.HasQueryFilter(x => x.TenantId == CurrentTenantId);

        var po = model.Entity<PurchaseOrder>();
        po.ToTable("purchase_orders");
        po.HasKey(x => new { x.TenantId, x.Id });
        po.HasIndex(x => new { x.TenantId, x.IssuedAt, x.Id });
        po.HasOne<PurchaseRequest>().WithMany().HasForeignKey(x => new { x.TenantId, x.RequestId }).OnDelete(DeleteBehavior.Restrict);
        po.HasIndex(x => new { x.TenantId, x.RequestId }).IsUnique();
        po.HasIndex(x => new { x.TenantId, x.Number }).IsUnique();
        po.HasOne<Supplier>().WithMany().HasForeignKey(x => new { x.TenantId, x.SupplierId }).OnDelete(DeleteBehavior.Restrict);
        po.HasOne<Warehouse>().WithMany().HasForeignKey(x => new { x.TenantId, x.WarehouseId }).OnDelete(DeleteBehavior.Restrict);
        po.Property(x => x.Number).HasMaxLength(40);
        po.HasQueryFilter(x => x.TenantId == CurrentTenantId);

        var item = model.Entity<OrderLine>();
        item.ToTable("purchase_order_lines", t => t.HasCheckConstraint("ck_po_line", "\"Quantity\" > 0 AND \"UnitPrice\" >= 0"));
        item.HasKey(x => new { x.TenantId, x.OrderId, x.ProductId });
        item.HasOne<PurchaseOrder>().WithMany(x => x.Lines).HasForeignKey(x => new { x.TenantId, x.OrderId });
        item.HasOne<Product>().WithMany().HasForeignKey(x => new { x.TenantId, x.ProductId }).OnDelete(DeleteBehavior.Restrict);
        item.Property(x => x.UnitPrice).HasPrecision(18, 2);
        item.Property(x => x.Unit).HasMaxLength(24);
        item.HasQueryFilter(x => x.TenantId == CurrentTenantId);

        var gr = model.Entity<GoodsReceipt>();
        gr.ToTable("goods_receipts", t => t.HasCheckConstraint("ck_gr_quantity", "\"Quantity\" > 0"));
        gr.HasKey(x => new { x.TenantId, x.Id });
        gr.HasIndex(x => new { x.TenantId, x.Number }).IsUnique();
        gr.HasOne<OrderLine>().WithMany().HasForeignKey(x => new { x.TenantId, x.OrderId, x.ProductId }).OnDelete(DeleteBehavior.Restrict);
        gr.Property(x => x.Number).HasMaxLength(40);
        gr.HasQueryFilter(x => x.TenantId == CurrentTenantId);
    }
}
