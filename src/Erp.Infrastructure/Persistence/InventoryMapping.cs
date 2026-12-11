using Erp.Domain.Modules.Inventory;
using Erp.Domain.Modules.MasterData;
using Microsoft.EntityFrameworkCore;

namespace Erp.Infrastructure.Persistence;

public sealed partial class ErpDbContext
{
    public DbSet<StockBalance> StockBalances => Set<StockBalance>();
    public DbSet<StockMovement> StockMovements => Set<StockMovement>();

    private void MapInventory(ModelBuilder model)
    {
        var balance = model.Entity<StockBalance>();
        balance.ToTable("stock_balances", t => t.HasCheckConstraint("ck_stock_nonnegative", "on_hand >= 0"));
        balance.HasKey(x => new { x.TenantId, x.ProductId, x.WarehouseId });
        balance.Property(x => x.TenantId).HasColumnName("tenant_id");
        balance.Property(x => x.ProductId).HasColumnName("product_id");
        balance.Property(x => x.WarehouseId).HasColumnName("warehouse_id");
        balance.Property(x => x.OnHand).HasColumnName("on_hand");
        balance.HasOne<Product>().WithMany().HasForeignKey(x => new { x.TenantId, x.ProductId }).OnDelete(DeleteBehavior.Restrict);
        balance.HasOne<Warehouse>().WithMany().HasForeignKey(x => new { x.TenantId, x.WarehouseId }).OnDelete(DeleteBehavior.Restrict);
        balance.HasQueryFilter(x => x.TenantId == CurrentTenantId);

        var movement = model.Entity<StockMovement>();
        movement.ToTable("stock_movements", t =>
        {
            t.HasCheckConstraint("ck_movement_quantity", "quantity > 0");
            t.HasCheckConstraint("ck_movement_warehouses", """
                (action = 'In' AND source_id IS NULL AND destination_id IS NOT NULL) OR
                (action = 'Out' AND source_id IS NOT NULL AND destination_id IS NULL) OR
                (action = 'Transfer' AND source_id IS NOT NULL AND destination_id IS NOT NULL AND source_id <> destination_id)
                """);
        });
        movement.HasKey(x => new { x.TenantId, x.Id });
        movement.Property(x => x.TenantId).HasColumnName("tenant_id");
        movement.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        movement.Property(x => x.ProductId).HasColumnName("product_id");
        movement.Property(x => x.SourceId).HasColumnName("source_id");
        movement.Property(x => x.DestinationId).HasColumnName("destination_id");
        movement.Property(x => x.Quantity).HasColumnName("quantity");
        movement.Property(x => x.Action).HasColumnName("action").HasConversion<string>().HasMaxLength(12);
        movement.Property(x => x.Reference).HasColumnName("reference").HasMaxLength(160);
        movement.Property(x => x.ActorId).HasColumnName("actor_id");
        movement.Property(x => x.PostedAt).HasColumnName("posted_at");
        movement.HasOne<Product>().WithMany().HasForeignKey(x => new { x.TenantId, x.ProductId }).OnDelete(DeleteBehavior.Restrict);
        movement.HasOne<Warehouse>().WithMany().HasForeignKey(x => new { x.TenantId, x.SourceId }).OnDelete(DeleteBehavior.Restrict);
        movement.HasOne<Warehouse>().WithMany().HasForeignKey(x => new { x.TenantId, x.DestinationId }).OnDelete(DeleteBehavior.Restrict);
        movement.HasIndex(x => new { x.TenantId, x.PostedAt, x.Id });
        movement.HasQueryFilter(x => x.TenantId == CurrentTenantId);
    }
}
