using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ASC.Migrations.MySql.SaaS.Migrations;

/// <inheritdoc />
public partial class _20261214141809_MigrationContext_Upgrade119 : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_identity_oauth_authorizations_identity_oauth_applications_ap~",
            table: "identity_oauth_authorizations");

        migrationBuilder.DropForeignKey(
            name: "FK_identity_oauth_tokens_identity_oauth_applications_applicatio~",
            table: "identity_oauth_tokens");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddForeignKey(
            name: "FK_identity_oauth_authorizations_identity_oauth_applications_ap~",
            table: "identity_oauth_authorizations",
            column: "application_id",
            principalTable: "identity_oauth_applications",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "FK_identity_oauth_tokens_identity_oauth_applications_applicatio~",
            table: "identity_oauth_tokens",
            column: "application_id",
            principalTable: "identity_oauth_applications",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);
    }
}
