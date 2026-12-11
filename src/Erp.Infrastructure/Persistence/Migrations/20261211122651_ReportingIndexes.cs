using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Erp.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ReportingIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_stock_movements_tenant_id_posted_at",
                table: "stock_movements");

            migrationBuilder.CreateIndex(
                name: "IX_stock_movements_tenant_id_posted_at_id",
                table: "stock_movements",
                columns: new[] { "tenant_id", "posted_at", "id" });

            migrationBuilder.CreateIndex(
                name: "IX_sales_orders_TenantId_CreatedAt_Id",
                table: "sales_orders",
                columns: new[] { "TenantId", "CreatedAt", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_sales_invoices_TenantId_IssuedAt_Id",
                table: "sales_invoices",
                columns: new[] { "TenantId", "IssuedAt", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_purchase_orders_TenantId_IssuedAt_Id",
                table: "purchase_orders",
                columns: new[] { "TenantId", "IssuedAt", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_approval_requests_TenantId_Status",
                table: "approval_requests",
                columns: new[] { "TenantId", "Status" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_stock_movements_tenant_id_posted_at_id",
                table: "stock_movements");

            migrationBuilder.DropIndex(
                name: "IX_sales_orders_TenantId_CreatedAt_Id",
                table: "sales_orders");

            migrationBuilder.DropIndex(
                name: "IX_sales_invoices_TenantId_IssuedAt_Id",
                table: "sales_invoices");

            migrationBuilder.DropIndex(
                name: "IX_purchase_orders_TenantId_IssuedAt_Id",
                table: "purchase_orders");

            migrationBuilder.DropIndex(
                name: "IX_approval_requests_TenantId_Status",
                table: "approval_requests");

            migrationBuilder.CreateIndex(
                name: "IX_stock_movements_tenant_id_posted_at",
                table: "stock_movements",
                columns: new[] { "tenant_id", "posted_at" });
        }
    }
}
