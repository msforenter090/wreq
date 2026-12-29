using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Wreq.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261229141740_AddItemRevision : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "Revision",
            table: "Items",
            type: "INTEGER",
            nullable: false,
            defaultValue: 1); // existing items start at revision 1, like new ones
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "Revision",
            table: "Items");
    }
}
