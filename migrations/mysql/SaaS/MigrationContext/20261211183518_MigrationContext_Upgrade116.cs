using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace ASC.Migrations.MySql.SaaS.Migrations;

/// <inheritdoc />
public partial class _20261211183518_MigrationContext_Upgrade116 : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.InsertData(
            table: "identity_oauth_scopes",
            columns: new[] { "id", "concurrency_token", "description", "descriptions", "display_name", "display_names", "group", "name", "properties", "resources", "type" },
            values: new object[,]
            {
                { "13cea272-d814-4f16-a253-5a25e09ed985", "13cea272-d814-4f16-a253-5a25e09ed985", null, null, null, null, "profiles", "accounts.self:write", null, null, "write" },
                { "72794f59-182e-4a0c-997a-d91e93087dd6", "72794f59-182e-4a0c-997a-d91e93087dd6", null, null, null, null, "rooms", "rooms:read", null, null, "read" },
                { "887bf87f-c9c9-40c2-8a57-d7574ba16ff3", "887bf87f-c9c9-40c2-8a57-d7574ba16ff3", null, null, null, null, "files", "files:read", null, null, "read" },
                { "8a3e92c1-a3cf-4c4f-80e7-7ee9b211e11d", "8a3e92c1-a3cf-4c4f-80e7-7ee9b211e11d", null, null, null, null, "accounts", "accounts:read", null, null, "read" },
                { "a01a636f-1f6b-4843-bdad-868f9d9d577a", "a01a636f-1f6b-4843-bdad-868f9d9d577a", null, null, null, null, "accounts", "accounts:write", null, null, "write" },
                { "ae870418-7842-411e-a3be-8cbf5d64f000", "ae870418-7842-411e-a3be-8cbf5d64f000", null, null, null, null, "openid", "openid", null, null, "openid" },
                { "cd83f5ad-3f10-4e05-851b-1efb77dbd9cd", "cd83f5ad-3f10-4e05-851b-1efb77dbd9cd", null, null, null, null, "rooms", "rooms:write", null, null, "write" },
                { "ce3f3a3f-e65a-4be8-9442-e9dcd73c03cc", "ce3f3a3f-e65a-4be8-9442-e9dcd73c03cc", null, null, null, null, "files", "files:write", null, null, "write" },
                { "dd13ca0c-24d8-4c3b-879a-0f74db58ec19", "dd13ca0c-24d8-4c3b-879a-0f74db58ec19", null, null, null, null, "profiles", "accounts.self:read", null, null, "read" }
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DeleteData(
            table: "identity_oauth_scopes",
            keyColumn: "id",
            keyValue: "13cea272-d814-4f16-a253-5a25e09ed985");

        migrationBuilder.DeleteData(
            table: "identity_oauth_scopes",
            keyColumn: "id",
            keyValue: "72794f59-182e-4a0c-997a-d91e93087dd6");

        migrationBuilder.DeleteData(
            table: "identity_oauth_scopes",
            keyColumn: "id",
            keyValue: "887bf87f-c9c9-40c2-8a57-d7574ba16ff3");

        migrationBuilder.DeleteData(
            table: "identity_oauth_scopes",
            keyColumn: "id",
            keyValue: "8a3e92c1-a3cf-4c4f-80e7-7ee9b211e11d");

        migrationBuilder.DeleteData(
            table: "identity_oauth_scopes",
            keyColumn: "id",
            keyValue: "a01a636f-1f6b-4843-bdad-868f9d9d577a");

        migrationBuilder.DeleteData(
            table: "identity_oauth_scopes",
            keyColumn: "id",
            keyValue: "ae870418-7842-411e-a3be-8cbf5d64f000");

        migrationBuilder.DeleteData(
            table: "identity_oauth_scopes",
            keyColumn: "id",
            keyValue: "cd83f5ad-3f10-4e05-851b-1efb77dbd9cd");

        migrationBuilder.DeleteData(
            table: "identity_oauth_scopes",
            keyColumn: "id",
            keyValue: "ce3f3a3f-e65a-4be8-9442-e9dcd73c03cc");

        migrationBuilder.DeleteData(
            table: "identity_oauth_scopes",
            keyColumn: "id",
            keyValue: "dd13ca0c-24d8-4c3b-879a-0f74db58ec19");
    }
}
