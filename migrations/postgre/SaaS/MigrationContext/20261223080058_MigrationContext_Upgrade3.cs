// Copyright (C) Ascensio System SIA, 2009-2026
//
// This program is a free software product. You can redistribute it and/or
// modify it under the terms of the GNU Affero General Public License (AGPL)
// version 3 as published by the Free Software Foundation, together with the
// additional terms provided in the LICENSE file.
//
// This program is distributed WITHOUT ANY WARRANTY, without even the implied
// warranty of MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. For
// details, see the GNU AGPL at: https://www.gnu.org/licenses/agpl-3.0.html
//
// You can contact Ascensio System SIA by email at info@onlyoffice.com
// or by postal mail at 20A-6 Ernesta Birznieka-Upisha Street, Riga,
// LV-1050, Latvia, European Union.
//
// The interactive user interfaces in modified versions of the Program
// are required to display Appropriate Legal Notices in accordance with
// Section 5 of the GNU AGPL version 3.
//
// No trademark rights are granted under this License.
//
// All non-code elements of the Product, including illustrations,
// icon sets, and technical writing content, are licensed under the
// Creative Commons Attribution-ShareAlike 4.0 International License:
// https://creativecommons.org/licenses/by-sa/4.0/legalcode
//
// This license applies only to such non-code elements and does not
// modify or replace the licensing terms applicable to the Program's
// source code, which remains licensed under the GNU Affero General
// Public License v3.
//
// SPDX-License-Identifier: AGPL-3.0-only

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace ASC.Migrations.PostgreSql.SaaS.Migrations;

/// <inheritdoc />
public partial class MigrationContext_Upgrade3 : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "files_share_link_keys",
            columns: table => new
            {
                tenant_id = table.Column<int>(type: "integer", nullable: false),
                link_id = table.Column<Guid>(type: "uuid", maxLength: 36, nullable: false),
                public_key = table.Column<string>(type: "citext", maxLength: 64, nullable: false),
                private_key_enc = table.Column<string>(type: "citext", nullable: false),
                proof_hash = table.Column<string>(type: "citext", maxLength: 64, nullable: false),
                create_on = table.Column<DateTime>(type: "timestamp(0) with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("files_share_link_keys_pkey", x => new { x.tenant_id, x.link_id });
                table.ForeignKey(
                    name: "FK_files_share_link_keys_tenants_tenants_tenant_id",
                    column: x => x.tenant_id,
                    principalTable: "tenants_tenants",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "files_share_link_secret_wraps",
            columns: table => new
            {
                tenant_id = table.Column<int>(type: "integer", nullable: false),
                link_id = table.Column<Guid>(type: "uuid", maxLength: 36, nullable: false),
                user_id = table.Column<Guid>(type: "uuid", maxLength: 36, nullable: false),
                public_key_id = table.Column<Guid>(type: "uuid", maxLength: 36, nullable: false),
                wrap = table.Column<string>(type: "citext", nullable: false),
                create_on = table.Column<DateTime>(type: "timestamp(0) with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("files_share_link_secret_wraps_pkey", x => new { x.tenant_id, x.link_id, x.user_id });
                table.ForeignKey(
                    name: "FK_files_share_link_secret_wraps_tenants_tenants_tenant_id",
                    column: x => x.tenant_id,
                    principalTable: "tenants_tenants",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "identity_oauth_applications",
            columns: table => new
            {
                id = table.Column<string>(type: "citext", maxLength: 36, nullable: false),
                tenant_id = table.Column<int>(type: "integer", nullable: false),
                description = table.Column<string>(type: "citext", nullable: true),
                logo = table.Column<string>(type: "citext", nullable: true),
                website_url = table.Column<string>(type: "citext", nullable: true),
                terms_url = table.Column<string>(type: "citext", nullable: true),
                policy_url = table.Column<string>(type: "citext", nullable: true),
                allowed_origins = table.Column<string>(type: "citext", nullable: true),
                encrypted_secret = table.Column<string>(type: "citext", nullable: true),
                allow_pkce = table.Column<bool>(type: "boolean", nullable: false),
                is_public = table.Column<bool>(type: "boolean", nullable: false),
                enabled = table.Column<bool>(type: "boolean", nullable: false),
                created_on = table.Column<DateTime>(type: "timestamp", nullable: false),
                created_by = table.Column<Guid>(type: "uuid", nullable: false),
                modified_on = table.Column<DateTime>(type: "timestamp", nullable: true),
                modified_by = table.Column<Guid>(type: "uuid", nullable: true),
                application_type = table.Column<string>(type: "citext", maxLength: 50, nullable: true),
                client_id = table.Column<string>(type: "citext", maxLength: 100, nullable: true),
                client_secret = table.Column<string>(type: "citext", nullable: true),
                client_type = table.Column<string>(type: "citext", maxLength: 50, nullable: true),
                concurrency_token = table.Column<string>(type: "citext", maxLength: 50, nullable: true),
                consent_type = table.Column<string>(type: "citext", maxLength: 50, nullable: true),
                display_name = table.Column<string>(type: "citext", maxLength: 256, nullable: true),
                display_names = table.Column<string>(type: "citext", nullable: true),
                json_web_key_set = table.Column<string>(type: "citext", nullable: true),
                permissions = table.Column<string>(type: "citext", nullable: true),
                post_logout_redirect_uris = table.Column<string>(type: "citext", nullable: true),
                properties = table.Column<string>(type: "citext", nullable: true),
                redirect_uris = table.Column<string>(type: "citext", nullable: true),
                requirements = table.Column<string>(type: "citext", nullable: true),
                settings = table.Column<string>(type: "citext", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_identity_oauth_applications", x => x.id);
                table.ForeignKey(
                    name: "FK_identity_oauth_applications_tenants_tenants_tenant_id",
                    column: x => x.tenant_id,
                    principalTable: "tenants_tenants",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "identity_oauth_authorizations",
            columns: table => new
            {
                id = table.Column<string>(type: "citext", maxLength: 36, nullable: false),
                tenant_id = table.Column<int>(type: "integer", nullable: false),
                application_id = table.Column<string>(type: "citext", maxLength: 36, nullable: true),
                modified_on = table.Column<DateTime>(type: "timestamp", nullable: false),
                concurrency_token = table.Column<string>(type: "citext", maxLength: 50, nullable: true),
                creation_date = table.Column<DateTime>(type: "timestamp", nullable: true),
                properties = table.Column<string>(type: "citext", nullable: true),
                scopes = table.Column<string>(type: "citext", nullable: true),
                status = table.Column<string>(type: "citext", maxLength: 50, nullable: true),
                subject = table.Column<string>(type: "citext", maxLength: 400, nullable: true),
                type = table.Column<string>(type: "citext", maxLength: 50, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_identity_oauth_authorizations", x => x.id);
                table.ForeignKey(
                    name: "FK_identity_oauth_authorizations_tenants_tenants_tenant_id",
                    column: x => x.tenant_id,
                    principalTable: "tenants_tenants",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "identity_oauth_java_moves",
            columns: table => new
            {
                client_id = table.Column<string>(type: "citext", maxLength: 36, nullable: false),
                principal_id = table.Column<string>(type: "citext", maxLength: 255, nullable: false),
                moved_on = table.Column<DateTime>(type: "timestamp(0) without time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_identity_oauth_java_moves", x => new { x.client_id, x.principal_id });
            });

        migrationBuilder.CreateTable(
            name: "identity_oauth_keys",
            columns: table => new
            {
                id = table.Column<string>(type: "citext", maxLength: 36, nullable: false),
                use = table.Column<string>(type: "citext", maxLength: 16, nullable: false),
                value = table.Column<string>(type: "citext", nullable: false),
                created_on = table.Column<DateTime>(type: "timestamp(0) without time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_identity_oauth_keys", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "identity_oauth_scopes",
            columns: table => new
            {
                id = table.Column<string>(type: "citext", maxLength: 36, nullable: false),
                group = table.Column<string>(type: "citext", maxLength: 255, nullable: false),
                type = table.Column<string>(type: "citext", maxLength: 255, nullable: false),
                concurrency_token = table.Column<string>(type: "citext", maxLength: 50, nullable: true),
                description = table.Column<string>(type: "citext", nullable: true),
                descriptions = table.Column<string>(type: "citext", nullable: true),
                display_name = table.Column<string>(type: "citext", maxLength: 255, nullable: true),
                display_names = table.Column<string>(type: "citext", nullable: true),
                name = table.Column<string>(type: "citext", maxLength: 200, nullable: true),
                properties = table.Column<string>(type: "citext", nullable: true),
                resources = table.Column<string>(type: "citext", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_identity_oauth_scopes", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "identity_oauth_tokens",
            columns: table => new
            {
                id = table.Column<string>(type: "citext", maxLength: 36, nullable: false),
                application_id = table.Column<string>(type: "citext", maxLength: 36, nullable: true),
                authorization_id = table.Column<string>(type: "citext", maxLength: 36, nullable: true),
                concurrency_token = table.Column<string>(type: "citext", maxLength: 50, nullable: true),
                creation_date = table.Column<DateTime>(type: "timestamp(0) without time zone", nullable: true),
                expiration_date = table.Column<DateTime>(type: "timestamp(0) without time zone", nullable: true),
                payload = table.Column<string>(type: "citext", nullable: true),
                properties = table.Column<string>(type: "citext", nullable: true),
                redemption_date = table.Column<DateTime>(type: "timestamp(0) without time zone", nullable: true),
                reference_id = table.Column<string>(type: "varchar", maxLength: 100, nullable: true),
                status = table.Column<string>(type: "citext", maxLength: 50, nullable: true),
                subject = table.Column<string>(type: "citext", maxLength: 400, nullable: true),
                type = table.Column<string>(type: "citext", maxLength: 150, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_identity_oauth_tokens", x => x.id);
                table.ForeignKey(
                    name: "FK_identity_oauth_tokens_identity_oauth_authorizations_authori~",
                    column: x => x.authorization_id,
                    principalTable: "identity_oauth_authorizations",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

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

        migrationBuilder.InsertData(
            table: "identity_scopes",
            columns: new[] { "name", "group", "type" },
            values: new object[,]
            {
                { "ai:read", "ai", "read" },
                { "ai:write", "ai", "write" }
            });

        migrationBuilder.InsertData(
            table: "tenants_quota",
            columns: new[] { "tenant", "description", "features", "name", "price", "product_id", "service_group", "service_name", "visible", "wallet" },
            values: new object[] { -19, null, "audit,ldap,sso,customization,thirdparty,restore,oauth,contentsearch,total_size:268435456000,file_size:1024,manager:1,statistic,year,free_backup:2:fixed,automationapi", "adminwalletyear", 220m, "1021", null, "adminyear", true, true });

        migrationBuilder.CreateIndex(
            name: "files_share_link_secret_wraps_tenant_id_user_id",
            table: "files_share_link_secret_wraps",
            columns: new[] { "tenant_id", "user_id" });

        migrationBuilder.CreateIndex(
            name: "idx_identity_oauth_applications_client_id",
            table: "identity_oauth_applications",
            column: "client_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "idx_identity_oauth_applications_tenant_id_created_on",
            table: "identity_oauth_applications",
            columns: new[] { "tenant_id", "created_on" });

        migrationBuilder.CreateIndex(
            name: "idx_identity_oauth_authorizations_app_status_subject_type",
            table: "identity_oauth_authorizations",
            columns: new[] { "application_id", "status", "subject", "type" });

        migrationBuilder.CreateIndex(
            name: "idx_identity_oauth_authorizations_creation_date",
            table: "identity_oauth_authorizations",
            column: "creation_date");

        migrationBuilder.CreateIndex(
            name: "idx_identity_oauth_authorizations_tenant_id_subject_modified_on",
            table: "identity_oauth_authorizations",
            columns: new[] { "tenant_id", "subject", "modified_on" });

        migrationBuilder.CreateIndex(
            name: "idx_identity_oauth_authorizations_type_modified_on",
            table: "identity_oauth_authorizations",
            columns: new[] { "type", "modified_on" });

        migrationBuilder.CreateIndex(
            name: "idx_identity_oauth_scopes_name",
            table: "identity_oauth_scopes",
            column: "name",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "idx_identity_oauth_tokens_app_subject_status_type",
            table: "identity_oauth_tokens",
            columns: new[] { "application_id", "subject", "status", "type" });

        migrationBuilder.CreateIndex(
            name: "idx_identity_oauth_tokens_authorization_id",
            table: "identity_oauth_tokens",
            column: "authorization_id");

        migrationBuilder.CreateIndex(
            name: "idx_identity_oauth_tokens_creation_date",
            table: "identity_oauth_tokens",
            column: "creation_date");

        migrationBuilder.CreateIndex(
            name: "idx_identity_oauth_tokens_reference_id",
            table: "identity_oauth_tokens",
            column: "reference_id",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "files_share_link_keys");

        migrationBuilder.DropTable(
            name: "files_share_link_secret_wraps");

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

        migrationBuilder.DeleteData(
            table: "identity_scopes",
            keyColumn: "name",
            keyValue: "ai:read");

        migrationBuilder.DeleteData(
            table: "identity_scopes",
            keyColumn: "name",
            keyValue: "ai:write");

        migrationBuilder.DeleteData(
            table: "tenants_quota",
            keyColumn: "tenant",
            keyValue: -19);
    }
}
