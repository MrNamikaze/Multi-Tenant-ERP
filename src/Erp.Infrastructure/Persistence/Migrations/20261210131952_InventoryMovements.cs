using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Erp.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InventoryMovements : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "stock_balances",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_id = table.Column<Guid>(type: "uuid", nullable: false),
                    warehouse_id = table.Column<Guid>(type: "uuid", nullable: false),
                    on_hand = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_stock_balances", x => new { x.tenant_id, x.product_id, x.warehouse_id });
                    table.CheckConstraint("ck_stock_nonnegative", "on_hand >= 0");
                    table.ForeignKey(
                        name: "FK_stock_balances_products_tenant_id_product_id",
                        columns: x => new { x.tenant_id, x.product_id },
                        principalTable: "products",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_stock_balances_warehouses_tenant_id_warehouse_id",
                        columns: x => new { x.tenant_id, x.warehouse_id },
                        principalTable: "warehouses",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "stock_movements",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_id = table.Column<Guid>(type: "uuid", nullable: false),
                    action = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    source_id = table.Column<Guid>(type: "uuid", nullable: true),
                    destination_id = table.Column<Guid>(type: "uuid", nullable: true),
                    quantity = table.Column<int>(type: "integer", nullable: false),
                    reference = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    actor_id = table.Column<string>(type: "text", nullable: false),
                    posted_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_stock_movements", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_movement_quantity", "quantity > 0");
                    table.CheckConstraint("ck_movement_warehouses", "(action = 'In' AND source_id IS NULL AND destination_id IS NOT NULL) OR\n(action = 'Out' AND source_id IS NOT NULL AND destination_id IS NULL) OR\n(action = 'Transfer' AND source_id IS NOT NULL AND destination_id IS NOT NULL AND source_id <> destination_id)");
                    table.ForeignKey(
                        name: "FK_stock_movements_products_tenant_id_product_id",
                        columns: x => new { x.tenant_id, x.product_id },
                        principalTable: "products",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_stock_movements_warehouses_tenant_id_destination_id",
                        columns: x => new { x.tenant_id, x.destination_id },
                        principalTable: "warehouses",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_stock_movements_warehouses_tenant_id_source_id",
                        columns: x => new { x.tenant_id, x.source_id },
                        principalTable: "warehouses",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_stock_balances_tenant_id_warehouse_id",
                table: "stock_balances",
                columns: new[] { "tenant_id", "warehouse_id" });

            migrationBuilder.CreateIndex(
                name: "IX_stock_movements_tenant_id_destination_id",
                table: "stock_movements",
                columns: new[] { "tenant_id", "destination_id" });

            migrationBuilder.CreateIndex(
                name: "IX_stock_movements_tenant_id_posted_at",
                table: "stock_movements",
                columns: new[] { "tenant_id", "posted_at" });

            migrationBuilder.CreateIndex(
                name: "IX_stock_movements_tenant_id_product_id",
                table: "stock_movements",
                columns: new[] { "tenant_id", "product_id" });

            migrationBuilder.CreateIndex(
                name: "IX_stock_movements_tenant_id_source_id",
                table: "stock_movements",
                columns: new[] { "tenant_id", "source_id" });

            migrationBuilder.Sql("""
                CREATE FUNCTION protect_stock_unit() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM stock_movements WHERE tenant_id = OLD.tenant_id AND product_id = OLD.id) THEN
                        RAISE EXCEPTION 'Base unit is locked by inventory history'
                            USING ERRCODE = '23514', CONSTRAINT = 'ck_stock_unit_locked';
                    END IF;
                    RETURN NEW;
                END;
                $$;
                CREATE TRIGGER product_stock_unit BEFORE UPDATE OF base_unit ON products
                    FOR EACH ROW WHEN (OLD.base_unit IS DISTINCT FROM NEW.base_unit)
                    EXECUTE FUNCTION protect_stock_unit();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TRIGGER product_stock_unit ON products; DROP FUNCTION protect_stock_unit();");
            migrationBuilder.DropTable(
                name: "stock_balances");

            migrationBuilder.DropTable(
                name: "stock_movements");
        }
    }
}
