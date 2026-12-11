using Erp.Domain.Modules.MasterData;
using Erp.Domain.Modules.Sales;
using Microsoft.EntityFrameworkCore;

namespace Erp.Infrastructure.Persistence;

public sealed partial class ErpDbContext
{
    public DbSet<SalesOrder> SalesOrders => Set<SalesOrder>();
    public DbSet<Delivery> Deliveries => Set<Delivery>();
    public DbSet<SalesInvoice> SalesInvoices => Set<SalesInvoice>();

    private void MapSales(ModelBuilder model)
    {
        var order = model.Entity<SalesOrder>();
        order.ToTable("sales_orders");
        order.HasKey(x => new { x.TenantId, x.Id });
        order.HasIndex(x => new { x.TenantId, x.CreatedAt, x.Id });
        order.HasIndex(x => new { x.TenantId, x.Number }).IsUnique();
        order.Property(x => x.Number).HasMaxLength(40);
        order.Property(x => x.Customer).HasMaxLength(160);
        order.Property(x => x.Address).HasMaxLength(500);
        order.HasOne<Warehouse>().WithMany().HasForeignKey(x => new { x.TenantId, x.WarehouseId }).OnDelete(DeleteBehavior.Restrict);
        order.HasQueryFilter(x => x.TenantId == CurrentTenantId);
        var line = model.Entity<SalesLine>();
        line.ToTable("sales_lines", t => t.HasCheckConstraint("ck_sales_line", "\"Quantity\" > 0 AND \"UnitPrice\" >= 0"));
        line.HasKey(x => new { x.TenantId, x.OrderId, x.ProductId });
        line.HasOne<SalesOrder>().WithMany(x => x.Lines).HasForeignKey(x => new { x.TenantId, x.OrderId });
        line.HasOne<Product>().WithMany().HasForeignKey(x => new { x.TenantId, x.ProductId }).OnDelete(DeleteBehavior.Restrict);
        line.Property(x => x.UnitPrice).HasPrecision(18, 2);
        line.Property(x => x.ProductName).HasMaxLength(200);
        line.Property(x => x.Unit).HasMaxLength(24);
        line.HasQueryFilter(x => x.TenantId == CurrentTenantId);
        var delivery = model.Entity<Delivery>();
        delivery.ToTable("sales_deliveries", t => t.HasCheckConstraint("ck_delivery_quantity", "\"Quantity\" > 0"));
        delivery.HasKey(x => new { x.TenantId, x.Id });
        delivery.HasIndex(x => new { x.TenantId, x.Number }).IsUnique();
        delivery.Property(x => x.Number).HasMaxLength(40);
        delivery.HasOne<SalesLine>().WithMany().HasForeignKey(x => new { x.TenantId, x.OrderId, x.ProductId }).OnDelete(DeleteBehavior.Restrict);
        delivery.HasQueryFilter(x => x.TenantId == CurrentTenantId);
        var invoice = model.Entity<SalesInvoice>();
        invoice.ToTable("sales_invoices");
        invoice.HasKey(x => new { x.TenantId, x.Id });
        invoice.HasIndex(x => new { x.TenantId, x.IssuedAt, x.Id });
        invoice.HasIndex(x => new { x.TenantId, x.Number }).IsUnique();
        invoice.HasIndex(x => new { x.TenantId, x.DeliveryId }).IsUnique();
        invoice.Property(x => x.Number).HasMaxLength(40);
        invoice.HasOne<Delivery>().WithMany().HasForeignKey(x => new { x.TenantId, x.DeliveryId }).OnDelete(DeleteBehavior.Restrict);
        invoice.HasQueryFilter(x => x.TenantId == CurrentTenantId);
    }
}
