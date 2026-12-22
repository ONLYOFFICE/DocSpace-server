using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace ASC.Migrations.MySql.SaaS.Migrations
{
    /// <inheritdoc />
    public partial class MigrationContext_Upgrade116 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "identity_oauth_applications",
                columns: table => new
                {
                    id = table.Column<string>(type: "varchar(36)", maxLength: 36, nullable: false, collation: "utf8_general_ci")
                        .Annotation("MySql:CharSet", "utf8"),
                    tenant_id = table.Column<int>(type: "int", nullable: false),
                    description = table.Column<string>(type: "text", nullable: true, collation: "utf8mb4_general_ci")
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    logo = table.Column<string>(type: "mediumtext", nullable: true, collation: "utf8_general_ci")
                        .Annotation("MySql:CharSet", "utf8"),
                    website_url = table.Column<string>(type: "text", nullable: true, collation: "utf8_general_ci")
                        .Annotation("MySql:CharSet", "utf8"),
                    terms_url = table.Column<string>(type: "text", nullable: true, collation: "utf8_general_ci")
                        .Annotation("MySql:CharSet", "utf8"),
                    policy_url = table.Column<string>(type: "text", nullable: true, collation: "utf8_general_ci")
                        .Annotation("MySql:CharSet", "utf8"),
                    allowed_origins = table.Column<string>(type: "text", nullable: true, collation: "utf8_general_ci")
                        .Annotation("MySql:CharSet", "utf8"),
                    encrypted_secret = table.Column<string>(type: "text", nullable: true, collation: "utf8_general_ci")
                        .Annotation("MySql:CharSet", "utf8"),
                    allow_pkce = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    is_public = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    enabled = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    created_on = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    created_by = table.Column<string>(type: "varchar(38)", nullable: false, collation: "utf8_general_ci")
                        .Annotation("MySql:CharSet", "utf8"),
                    modified_on = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    modified_by = table.Column<string>(type: "varchar(38)", nullable: true, collation: "utf8_general_ci")
                        .Annotation("MySql:CharSet", "utf8"),
                    application_type = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: true, collation: "utf8_general_ci")
                        .Annotation("MySql:CharSet", "utf8"),
                    client_id = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: true, collation: "utf8_general_ci")
                        .Annotation("MySql:CharSet", "utf8"),
                    client_secret = table.Column<string>(type: "text", nullable: true, collation: "utf8_general_ci")
                        .Annotation("MySql:CharSet", "utf8"),
                    client_type = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: true, collation: "utf8_general_ci")
                        .Annotation("MySql:CharSet", "utf8"),
                    concurrency_token = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: true, collation: "utf8_general_ci")
                        .Annotation("MySql:CharSet", "utf8"),
                    consent_type = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: true, collation: "utf8_general_ci")
                        .Annotation("MySql:CharSet", "utf8"),
                    display_name = table.Column<string>(type: "varchar(256)", maxLength: 256, nullable: true, collation: "utf8mb4_general_ci")
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    display_names = table.Column<string>(type: "text", nullable: true, collation: "utf8mb4_general_ci")
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    json_web_key_set = table.Column<string>(type: "text", nullable: true, collation: "utf8_general_ci")
                        .Annotation("MySql:CharSet", "utf8"),
                    permissions = table.Column<string>(type: "text", nullable: true, collation: "utf8_general_ci")
                        .Annotation("MySql:CharSet", "utf8"),
                    post_logout_redirect_uris = table.Column<string>(type: "text", nullable: true, collation: "utf8_general_ci")
                        .Annotation("MySql:CharSet", "utf8"),
                    properties = table.Column<string>(type: "text", nullable: true, collation: "utf8_general_ci")
                        .Annotation("MySql:CharSet", "utf8"),
                    redirect_uris = table.Column<string>(type: "text", nullable: true, collation: "utf8_general_ci")
                        .Annotation("MySql:CharSet", "utf8"),
                    requirements = table.Column<string>(type: "text", nullable: true, collation: "utf8_general_ci")
                        .Annotation("MySql:CharSet", "utf8"),
                    settings = table.Column<string>(type: "text", nullable: true, collation: "utf8_general_ci")
                        .Annotation("MySql:CharSet", "utf8")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PRIMARY", x => x.id);
                    table.ForeignKey(
                        name: "FK_identity_oauth_applications_tenants_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants_tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySql:CharSet", "utf8");

            migrationBuilder.CreateTable(
                name: "identity_oauth_authorizations",
                columns: table => new
                {
                    id = table.Column<string>(type: "varchar(36)", maxLength: 36, nullable: false, collation: "utf8_general_ci")
                        .Annotation("MySql:CharSet", "utf8"),
                    tenant_id = table.Column<int>(type: "int", nullable: false),
                    application_id = table.Column<string>(type: "varchar(36)", maxLength: 36, nullable: true, collation: "utf8_general_ci")
                        .Annotation("MySql:CharSet", "utf8"),
                    modified_on = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    concurrency_token = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: true, collation: "utf8_general_ci")
                        .Annotation("MySql:CharSet", "utf8"),
                    creation_date = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    properties = table.Column<string>(type: "text", nullable: true, collation: "utf8_general_ci")
                        .Annotation("MySql:CharSet", "utf8"),
                    scopes = table.Column<string>(type: "text", nullable: true, collation: "utf8_general_ci")
                        .Annotation("MySql:CharSet", "utf8"),
                    status = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: true, collation: "utf8_general_ci")
                        .Annotation("MySql:CharSet", "utf8"),
                    subject = table.Column<string>(type: "varchar(400)", maxLength: 400, nullable: true, collation: "utf8_general_ci")
                        .Annotation("MySql:CharSet", "utf8"),
                    type = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: true, collation: "utf8_general_ci")
                        .Annotation("MySql:CharSet", "utf8")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PRIMARY", x => x.id);
                    table.ForeignKey(
                        name: "FK_identity_oauth_authorizations_tenants_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants_tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySql:CharSet", "utf8");

            migrationBuilder.CreateTable(
                name: "identity_oauth_java_moves",
                columns: table => new
                {
                    client_id = table.Column<string>(type: "varchar(36)", maxLength: 36, nullable: false, collation: "utf8_general_ci")
                        .Annotation("MySql:CharSet", "utf8"),
                    principal_id = table.Column<string>(type: "varchar(255)", maxLength: 255, nullable: false, collation: "utf8_general_ci")
                        .Annotation("MySql:CharSet", "utf8"),
                    moved_on = table.Column<DateTime>(type: "datetime", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PRIMARY", x => new { x.client_id, x.principal_id });
                })
                .Annotation("MySql:CharSet", "utf8");

            migrationBuilder.CreateTable(
                name: "identity_oauth_keys",
                columns: table => new
                {
                    id = table.Column<string>(type: "varchar(36)", maxLength: 36, nullable: false, collation: "utf8_general_ci")
                        .Annotation("MySql:CharSet", "utf8"),
                    use = table.Column<string>(type: "varchar(16)", maxLength: 16, nullable: false, collation: "utf8_general_ci")
                        .Annotation("MySql:CharSet", "utf8"),
                    value = table.Column<string>(type: "text", nullable: false, collation: "utf8_general_ci")
                        .Annotation("MySql:CharSet", "utf8"),
                    created_on = table.Column<DateTime>(type: "datetime", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PRIMARY", x => x.id);
                })
                .Annotation("MySql:CharSet", "utf8");

            migrationBuilder.CreateTable(
                name: "identity_oauth_scopes",
                columns: table => new
                {
                    id = table.Column<string>(type: "varchar(36)", maxLength: 36, nullable: false, collation: "utf8_general_ci")
                        .Annotation("MySql:CharSet", "utf8"),
                    group = table.Column<string>(type: "varchar(255)", maxLength: 255, nullable: false, collation: "utf8_general_ci")
                        .Annotation("MySql:CharSet", "utf8"),
                    type = table.Column<string>(type: "varchar(255)", maxLength: 255, nullable: false, collation: "utf8_general_ci")
                        .Annotation("MySql:CharSet", "utf8"),
                    concurrency_token = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: true, collation: "utf8_general_ci")
                        .Annotation("MySql:CharSet", "utf8"),
                    description = table.Column<string>(type: "text", nullable: true, collation: "utf8_general_ci")
                        .Annotation("MySql:CharSet", "utf8"),
                    descriptions = table.Column<string>(type: "text", nullable: true, collation: "utf8_general_ci")
                        .Annotation("MySql:CharSet", "utf8"),
                    display_name = table.Column<string>(type: "varchar(255)", maxLength: 255, nullable: true, collation: "utf8_general_ci")
                        .Annotation("MySql:CharSet", "utf8"),
                    display_names = table.Column<string>(type: "text", nullable: true, collation: "utf8_general_ci")
                        .Annotation("MySql:CharSet", "utf8"),
                    name = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: true, collation: "utf8_general_ci")
                        .Annotation("MySql:CharSet", "utf8"),
                    properties = table.Column<string>(type: "text", nullable: true, collation: "utf8_general_ci")
                        .Annotation("MySql:CharSet", "utf8"),
                    resources = table.Column<string>(type: "text", nullable: true, collation: "utf8_general_ci")
                        .Annotation("MySql:CharSet", "utf8")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PRIMARY", x => x.id);
                })
                .Annotation("MySql:CharSet", "utf8");

            migrationBuilder.CreateTable(
                name: "identity_oauth_tokens",
                columns: table => new
                {
                    id = table.Column<string>(type: "varchar(36)", maxLength: 36, nullable: false, collation: "utf8_general_ci")
                        .Annotation("MySql:CharSet", "utf8"),
                    application_id = table.Column<string>(type: "varchar(36)", maxLength: 36, nullable: true, collation: "utf8_general_ci")
                        .Annotation("MySql:CharSet", "utf8"),
                    authorization_id = table.Column<string>(type: "varchar(36)", maxLength: 36, nullable: true, collation: "utf8_general_ci")
                        .Annotation("MySql:CharSet", "utf8"),
                    concurrency_token = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: true, collation: "utf8_general_ci")
                        .Annotation("MySql:CharSet", "utf8"),
                    creation_date = table.Column<DateTime>(type: "datetime", nullable: true),
                    expiration_date = table.Column<DateTime>(type: "datetime", nullable: true),
                    payload = table.Column<string>(type: "text", nullable: true, collation: "utf8_general_ci")
                        .Annotation("MySql:CharSet", "utf8"),
                    properties = table.Column<string>(type: "text", nullable: true, collation: "utf8_general_ci")
                        .Annotation("MySql:CharSet", "utf8"),
                    redemption_date = table.Column<DateTime>(type: "datetime", nullable: true),
                    reference_id = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: true, collation: "utf8_bin")
                        .Annotation("MySql:CharSet", "utf8"),
                    status = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: true, collation: "utf8_general_ci")
                        .Annotation("MySql:CharSet", "utf8"),
                    subject = table.Column<string>(type: "varchar(400)", maxLength: 400, nullable: true, collation: "utf8_general_ci")
                        .Annotation("MySql:CharSet", "utf8"),
                    type = table.Column<string>(type: "varchar(150)", maxLength: 150, nullable: true, collation: "utf8_general_ci")
                        .Annotation("MySql:CharSet", "utf8")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PRIMARY", x => x.id);
                    table.ForeignKey(
                        name: "FK_identity_oauth_tokens_identity_oauth_authorizations_authoriz~",
                        column: x => x.authorization_id,
                        principalTable: "identity_oauth_authorizations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySql:CharSet", "utf8");

            migrationBuilder.InsertData(
                table: "identity_oauth_scopes",
                columns: new[] { "id", "concurrency_token", "description", "descriptions", "display_name", "display_names", "group", "name", "properties", "resources", "type" },
                values: new object[,]
                {
                    { "13cea272-d814-4f16-a253-5a25e09ed985", "13cea272-d814-4f16-a253-5a25e09ed985", null, null, null, null, "profiles", "accounts.self:write", null, null, "write" },
                    { "5ed95d9c-d659-48b5-8497-e1aaa796d1cf", "5ed95d9c-d659-48b5-8497-e1aaa796d1cf", null, null, null, null, "ai", "ai:write", null, null, "write" },
                    { "6b2af41d-78bc-45da-a325-6fe89ece7733", "6b2af41d-78bc-45da-a325-6fe89ece7733", null, null, null, null, "ai", "ai:read", null, null, "read" },
                    { "72794f59-182e-4a0c-997a-d91e93087dd6", "72794f59-182e-4a0c-997a-d91e93087dd6", null, null, null, null, "rooms", "rooms:read", null, null, "read" },
                    { "887bf87f-c9c9-40c2-8a57-d7574ba16ff3", "887bf87f-c9c9-40c2-8a57-d7574ba16ff3", null, null, null, null, "files", "files:read", null, null, "read" },
                    { "8a3e92c1-a3cf-4c4f-80e7-7ee9b211e11d", "8a3e92c1-a3cf-4c4f-80e7-7ee9b211e11d", null, null, null, null, "accounts", "accounts:read", null, null, "read" },
                    { "a01a636f-1f6b-4843-bdad-868f9d9d577a", "a01a636f-1f6b-4843-bdad-868f9d9d577a", null, null, null, null, "accounts", "accounts:write", null, null, "write" },
                    { "ae870418-7842-411e-a3be-8cbf5d64f000", "ae870418-7842-411e-a3be-8cbf5d64f000", null, null, null, null, "openid", "openid", null, null, "openid" },
                    { "cd83f5ad-3f10-4e05-851b-1efb77dbd9cd", "cd83f5ad-3f10-4e05-851b-1efb77dbd9cd", null, null, null, null, "rooms", "rooms:write", null, null, "write" },
                    { "ce3f3a3f-e65a-4be8-9442-e9dcd73c03cc", "ce3f3a3f-e65a-4be8-9442-e9dcd73c03cc", null, null, null, null, "files", "files:write", null, null, "write" },
                    { "dd13ca0c-24d8-4c3b-879a-0f74db58ec19", "dd13ca0c-24d8-4c3b-879a-0f74db58ec19", null, null, null, null, "profiles", "accounts.self:read", null, null, "read" }
                });

            migrationBuilder.CreateIndex(
                name: "client_id",
                table: "identity_oauth_applications",
                column: "client_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "tenant_id_created_on",
                table: "identity_oauth_applications",
                columns: new[] { "tenant_id", "created_on" });

            migrationBuilder.CreateIndex(
                name: "application_id_status_subject_type",
                table: "identity_oauth_authorizations",
                columns: new[] { "application_id", "status", "subject", "type" });

            migrationBuilder.CreateIndex(
                name: "creation_date",
                table: "identity_oauth_authorizations",
                column: "creation_date");

            migrationBuilder.CreateIndex(
                name: "tenant_id_subject_modified_on",
                table: "identity_oauth_authorizations",
                columns: new[] { "tenant_id", "subject", "modified_on" });

            migrationBuilder.CreateIndex(
                name: "type_modified_on",
                table: "identity_oauth_authorizations",
                columns: new[] { "type", "modified_on" });

            migrationBuilder.CreateIndex(
                name: "name",
                table: "identity_oauth_scopes",
                column: "name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "application_id_subject_status_type",
                table: "identity_oauth_tokens",
                columns: new[] { "application_id", "subject", "status", "type" });

            migrationBuilder.CreateIndex(
                name: "authorization_id",
                table: "identity_oauth_tokens",
                column: "authorization_id");

            migrationBuilder.CreateIndex(
                name: "creation_date",
                table: "identity_oauth_tokens",
                column: "creation_date");

            migrationBuilder.CreateIndex(
                name: "reference_id",
                table: "identity_oauth_tokens",
                column: "reference_id",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "identity_oauth_applications");

            migrationBuilder.DropTable(
                name: "identity_oauth_java_moves");

            migrationBuilder.DropTable(
                name: "identity_oauth_keys");

            migrationBuilder.DropTable(
                name: "identity_oauth_scopes");

            migrationBuilder.DropTable(
                name: "identity_oauth_tokens");

            migrationBuilder.DropTable(
                name: "identity_oauth_authorizations");
        }
    }
}
