using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Wreq.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261229150559_AddLinkReviews : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<long>(
            name: "ReviewedAtUtc",
            table: "Links",
            type: "INTEGER",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "ReviewedBy",
            table: "Links",
            type: "TEXT",
            maxLength: 320,
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "ReviewedAtUtc",
            table: "Links");

        migrationBuilder.DropColumn(
            name: "ReviewedBy",
            table: "Links");
    }
}
