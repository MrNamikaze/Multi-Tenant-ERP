using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Erp.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CompanyAuthorization : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "role_id",
                table: "tenant_memberships",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "company_roles",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    normalized_name = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    permissions = table.Column<string[]>(type: "text[]", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_company_roles", x => new { x.tenant_id, x.id });
                    table.ForeignKey(
                        name: "FK_company_roles_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_tenant_memberships_tenant_id_role_id",
                table: "tenant_memberships",
                columns: new[] { "tenant_id", "role_id" });

            migrationBuilder.CreateIndex(
                name: "ux_company_roles_name",
                table: "company_roles",
                columns: new[] { "tenant_id", "normalized_name" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_tenant_memberships_company_roles_tenant_id_role_id",
                table: "tenant_memberships",
                columns: new[] { "tenant_id", "role_id" },
                principalTable: "company_roles",
                principalColumns: new[] { "tenant_id", "id" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_tenant_memberships_company_roles_tenant_id_role_id",
                table: "tenant_memberships");

            migrationBuilder.DropTable(
                name: "company_roles");

            migrationBuilder.DropIndex(
                name: "IX_tenant_memberships_tenant_id_role_id",
                table: "tenant_memberships");

            migrationBuilder.DropColumn(
                name: "role_id",
                table: "tenant_memberships");
        }
    }
}
