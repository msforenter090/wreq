using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Wreq.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261229220154_AddLeftInitialStatus : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "LeftInitialStatus",
            table: "ItemVersions",
            type: "INTEGER",
            nullable: false,
            defaultValue: false);

        // Known from the data: a version only got a successor, or a review of a link to it, after it left its initial status.
        // Which status is the initial one is only in the workflow file, so the service checks the status of the others itself.
        migrationBuilder.Sql("""
            UPDATE "ItemVersions" SET "LeftInitialStatus" = 1
            WHERE EXISTS (
                SELECT 1 FROM "Items" i WHERE i."Id" = "ItemVersions"."ItemId" AND i."CurrentVersion" > "ItemVersions"."Version")
            OR EXISTS (
                SELECT 1 FROM "Links" l WHERE l."ToItemId" = "ItemVersions"."ItemId"
                    AND l."ReviewedToVersion" = "ItemVersions"."Version" AND l."ReviewedAtUtc" IS NOT NULL);
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "LeftInitialStatus",
            table: "ItemVersions");
    }
}
