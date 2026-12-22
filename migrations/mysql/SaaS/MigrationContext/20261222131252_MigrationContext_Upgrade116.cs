using System;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ASC.Migrations.MySql.SaaS.Migrations;

/// <inheritdoc />
public partial class _20261222131252_MigrationContext_Upgrade116 : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "files_knowledge_website",
            columns: table => new
            {
                id = table.Column<int>(type: "int", nullable: false)
                    .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                tenant_id = table.Column<int>(type: "int", nullable: false),
                room_id = table.Column<int>(type: "int", nullable: false),
                url = table.Column<string>(type: "varchar(2048)", nullable: false, collation: "utf8mb4_general_ci")
                    .Annotation("MySql:CharSet", "utf8mb4"),
                url_hash = table.Column<string>(type: "char(64)", nullable: false, collation: "utf8_general_ci")
                    .Annotation("MySql:CharSet", "utf8"),
                title = table.Column<string>(type: "varchar(400)", nullable: true, collation: "utf8mb4_general_ci")
                    .Annotation("MySql:CharSet", "utf8mb4"),
                sort_title = table.Column<string>(type: "varchar(400)", nullable: true, computedColumnSql: "LEFT(COALESCE(`title`, SUBSTRING(`url`, LOCATE('://', `url`) + 3)), 400)", stored: true, collation: "utf8mb4_general_ci")
                    .Annotation("MySql:CharSet", "utf8mb4"),
                create_by = table.Column<string>(type: "char(38)", nullable: false, collation: "utf8_general_ci")
                    .Annotation("MySql:CharSet", "utf8"),
                create_on = table.Column<DateTime>(type: "datetime", nullable: false),
                vectorization_status = table.Column<int>(type: "int", nullable: false),
                deleted_on = table.Column<DateTime>(type: "datetime", nullable: true),
                active_url_hash = table.Column<string>(type: "char(64)", nullable: true, computedColumnSql: "IF(`deleted_on` IS NULL, `url_hash`, NULL)", stored: true, collation: "utf8_general_ci")
                    .Annotation("MySql:CharSet", "utf8")
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_files_knowledge_website", x => x.id);
                table.ForeignKey(
                    name: "FK_files_knowledge_website_tenants_tenants_tenant_id",
                    column: x => x.tenant_id,
                    principalTable: "tenants_tenants",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            })
            .Annotation("MySql:CharSet", "utf8");

        migrationBuilder.CreateIndex(
            name: "idx_knowledge_website_created",
            table: "files_knowledge_website",
            columns: new[] { "tenant_id", "room_id", "create_on" });

        migrationBuilder.CreateIndex(
            name: "idx_knowledge_website_deleted",
            table: "files_knowledge_website",
            column: "deleted_on");

        migrationBuilder.CreateIndex(
            name: "idx_knowledge_website_sort_title",
            table: "files_knowledge_website",
            columns: new[] { "tenant_id", "room_id", "deleted_on", "sort_title" });

        migrationBuilder.CreateIndex(
            name: "uq_knowledge_website_url",
            table: "files_knowledge_website",
            columns: new[] { "tenant_id", "room_id", "active_url_hash" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "files_knowledge_website");
    }
}
