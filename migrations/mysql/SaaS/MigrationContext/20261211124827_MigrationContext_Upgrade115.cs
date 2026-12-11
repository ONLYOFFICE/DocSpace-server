using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ASC.Migrations.MySql.SaaS.Migrations;

/// <inheritdoc />
public partial class _20261211124827_MigrationContext_Upgrade115 : Migration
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
                description = table.Column<string>(type: "text", nullable: true, collation: "utf8_general_ci")
                    .Annotation("MySql:CharSet", "utf8"),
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
                created_on = table.Column<DateTime>(type: "datetime", nullable: false),
                created_by = table.Column<string>(type: "varchar(38)", nullable: false, collation: "utf8_general_ci")
                    .Annotation("MySql:CharSet", "utf8"),
                modified_on = table.Column<DateTime>(type: "datetime", nullable: true),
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
                display_name = table.Column<string>(type: "varchar(255)", maxLength: 255, nullable: true, collation: "utf8_general_ci")
                    .Annotation("MySql:CharSet", "utf8"),
                display_names = table.Column<string>(type: "text", nullable: true, collation: "utf8_general_ci")
                    .Annotation("MySql:CharSet", "utf8"),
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
            name: "identity_oauth_authorizations",
            columns: table => new
            {
                id = table.Column<string>(type: "varchar(36)", maxLength: 36, nullable: false, collation: "utf8_general_ci")
                    .Annotation("MySql:CharSet", "utf8"),
                tenant_id = table.Column<int>(type: "int", nullable: false),
                modified_on = table.Column<DateTime>(type: "datetime", nullable: false),
                application_id = table.Column<string>(type: "varchar(36)", maxLength: 36, nullable: true, collation: "utf8_general_ci")
                    .Annotation("MySql:CharSet", "utf8"),
                concurrency_token = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: true, collation: "utf8_general_ci")
                    .Annotation("MySql:CharSet", "utf8"),
                creation_date = table.Column<DateTime>(type: "datetime", nullable: true),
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
                    name: "FK_identity_oauth_authorizations_identity_oauth_applications_ap~",
                    column: x => x.application_id,
                    principalTable: "identity_oauth_applications",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_identity_oauth_authorizations_tenants_tenants_tenant_id",
                    column: x => x.tenant_id,
                    principalTable: "tenants_tenants",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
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
                    name: "FK_identity_oauth_tokens_identity_oauth_applications_applicatio~",
                    column: x => x.application_id,
                    principalTable: "identity_oauth_applications",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_identity_oauth_tokens_identity_oauth_authorizations_authoriz~",
                    column: x => x.authorization_id,
                    principalTable: "identity_oauth_authorizations",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            })
            .Annotation("MySql:CharSet", "utf8");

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
            name: "tenant_id_subject_modified_on",
            table: "identity_oauth_authorizations",
            columns: new[] { "tenant_id", "subject", "modified_on" });

        migrationBuilder.CreateIndex(
            name: "name",
            table: "identity_oauth_scopes",
            column: "name",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "application_id_status_subject_type",
            table: "identity_oauth_tokens",
            columns: new[] { "application_id", "status", "subject", "type" });

        migrationBuilder.CreateIndex(
            name: "authorization_id",
            table: "identity_oauth_tokens",
            column: "authorization_id");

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
            name: "identity_oauth_scopes");

        migrationBuilder.DropTable(
            name: "identity_oauth_tokens");

        migrationBuilder.DropTable(
            name: "identity_oauth_authorizations");

        migrationBuilder.DropTable(
            name: "identity_oauth_applications");
    }
}
