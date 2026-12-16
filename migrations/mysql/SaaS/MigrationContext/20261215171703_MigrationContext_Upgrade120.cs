using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace ASC.Migrations.MySql.SaaS.Migrations;

/// <inheritdoc />
public partial class _20261215171703_MigrationContext_Upgrade120 : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.InsertData(
            table: "identity_oauth_scopes",
            columns: new[] { "id", "concurrency_token", "description", "descriptions", "display_name", "display_names", "group", "name", "properties", "resources", "type" },
            values: new object[,]
            {
                { "5ed95d9c-d659-48b5-8497-e1aaa796d1cf", "5ed95d9c-d659-48b5-8497-e1aaa796d1cf", null, null, null, null, "ai", "ai:write", null, null, "write" },
                { "6b2af41d-78bc-45da-a325-6fe89ece7733", "6b2af41d-78bc-45da-a325-6fe89ece7733", null, null, null, null, "ai", "ai:read", null, null, "read" }
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DeleteData(
            table: "identity_oauth_scopes",
            keyColumn: "id",
            keyValue: "5ed95d9c-d659-48b5-8497-e1aaa796d1cf");

        migrationBuilder.DeleteData(
            table: "identity_oauth_scopes",
            keyColumn: "id",
            keyValue: "6b2af41d-78bc-45da-a325-6fe89ece7733");
    }
}
