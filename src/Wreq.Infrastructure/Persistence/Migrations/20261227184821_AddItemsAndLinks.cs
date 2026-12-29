using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Wreq.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261227184821_AddItemsAndLinks : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Items",
            columns: table => new
            {
                Id = table.Column<int>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                PublicId = table.Column<Guid>(type: "TEXT", nullable: false),
                ProjectId = table.Column<int>(type: "INTEGER", nullable: false),
                Type = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                Path = table.Column<string>(type: "TEXT", maxLength: 4096, nullable: false),
                CurrentVersion = table.Column<int>(type: "INTEGER", nullable: false),
                CreatedAtUtc = table.Column<long>(type: "INTEGER", nullable: false),
                CreatedBy = table.Column<string>(type: "TEXT", maxLength: 320, nullable: false),
                UpdatedAtUtc = table.Column<long>(type: "INTEGER", nullable: false),
                UpdatedBy = table.Column<string>(type: "TEXT", maxLength: 320, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Items", x => x.Id);
                table.ForeignKey(
                    name: "FK_Items_Projects_ProjectId",
                    column: x => x.ProjectId,
                    principalTable: "Projects",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "ItemVersions",
            columns: table => new
            {
                ItemId = table.Column<int>(type: "INTEGER", nullable: false),
                Version = table.Column<int>(type: "INTEGER", nullable: false),
                Status = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                CreatedAtUtc = table.Column<long>(type: "INTEGER", nullable: false),
                CreatedBy = table.Column<string>(type: "TEXT", maxLength: 320, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ItemVersions", x => new { x.ItemId, x.Version });
                table.ForeignKey(
                    name: "FK_ItemVersions_Items_ItemId",
                    column: x => x.ItemId,
                    principalTable: "Items",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "Links",
            columns: table => new
            {
                Id = table.Column<int>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                PublicId = table.Column<Guid>(type: "TEXT", nullable: false),
                ProjectId = table.Column<int>(type: "INTEGER", nullable: false),
                Type = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                FromItemId = table.Column<int>(type: "INTEGER", nullable: false),
                ToItemId = table.Column<int>(type: "INTEGER", nullable: false),
                ReviewedToVersion = table.Column<int>(type: "INTEGER", nullable: false),
                CreatedAtUtc = table.Column<long>(type: "INTEGER", nullable: false),
                CreatedBy = table.Column<string>(type: "TEXT", maxLength: 320, nullable: false),
                RemovedAtUtc = table.Column<long>(type: "INTEGER", nullable: true),
                RemovedBy = table.Column<string>(type: "TEXT", maxLength: 320, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Links", x => x.Id);
                table.ForeignKey(
                    name: "FK_Links_Items_FromItemId",
                    column: x => x.FromItemId,
                    principalTable: "Items",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_Links_Items_ToItemId",
                    column: x => x.ToItemId,
                    principalTable: "Items",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_Links_Projects_ProjectId",
                    column: x => x.ProjectId,
                    principalTable: "Projects",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "ItemFieldValues",
            columns: table => new
            {
                ItemId = table.Column<int>(type: "INTEGER", nullable: false),
                Version = table.Column<int>(type: "INTEGER", nullable: false),
                Field = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                TextValue = table.Column<string>(type: "TEXT", nullable: true),
                IntegerValue = table.Column<long>(type: "INTEGER", nullable: true),
                MarkdownValue = table.Column<string>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ItemFieldValues", x => new { x.ItemId, x.Version, x.Field });
                table.CheckConstraint("CK_ItemFieldValues_OneValue", "(TextValue IS NOT NULL) + (IntegerValue IS NOT NULL) + (MarkdownValue IS NOT NULL) = 1");
                table.ForeignKey(
                    name: "FK_ItemFieldValues_ItemVersions_ItemId_Version",
                    columns: x => new { x.ItemId, x.Version },
                    principalTable: "ItemVersions",
                    principalColumns: new[] { "ItemId", "Version" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_ItemFieldValues_Field_IntegerValue",
            table: "ItemFieldValues",
            columns: new[] { "Field", "IntegerValue" });

        migrationBuilder.CreateIndex(
            name: "IX_ItemFieldValues_Field_TextValue",
            table: "ItemFieldValues",
            columns: new[] { "Field", "TextValue" });

        migrationBuilder.CreateIndex(
            name: "IX_Items_ProjectId_Path",
            table: "Items",
            columns: new[] { "ProjectId", "Path" });

        migrationBuilder.CreateIndex(
            name: "IX_Items_ProjectId_Type",
            table: "Items",
            columns: new[] { "ProjectId", "Type" });

        migrationBuilder.CreateIndex(
            name: "IX_Items_PublicId",
            table: "Items",
            column: "PublicId",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_Links_FromItemId",
            table: "Links",
            column: "FromItemId");

        migrationBuilder.CreateIndex(
            name: "IX_Links_ProjectId",
            table: "Links",
            column: "ProjectId");

        migrationBuilder.CreateIndex(
            name: "IX_Links_PublicId",
            table: "Links",
            column: "PublicId",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_Links_ToItemId",
            table: "Links",
            column: "ToItemId");

        migrationBuilder.CreateIndex(
            name: "IX_Links_Type_FromItemId_ToItemId",
            table: "Links",
            columns: new[] { "Type", "FromItemId", "ToItemId" },
            unique: true,
            filter: "RemovedAtUtc IS NULL");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "ItemFieldValues");

        migrationBuilder.DropTable(
            name: "Links");

        migrationBuilder.DropTable(
            name: "ItemVersions");

        migrationBuilder.DropTable(
            name: "Items");
    }
}
