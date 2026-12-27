using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Wreq.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261227145714_StoreTimestampsAsUnixMilliseconds : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterColumn<long>(
            name: "CreatedAtUtc",
            table: "Workflows",
            type: "INTEGER",
            nullable: false,
            oldClrType: typeof(DateTime),
            oldType: "TEXT");

        migrationBuilder.AlterColumn<long>(
            name: "CreatedAtUtc",
            table: "Projects",
            type: "INTEGER",
            nullable: false,
            oldClrType: typeof(DateTime),
            oldType: "TEXT");

        // AlterColumn copies the old values unchanged, so convert existing date text
        // (e.g. '2026-12-27 14:07:19.6623807') to Unix milliseconds.
        foreach (var table in new[] { "Workflows", "Projects" })
        {
            migrationBuilder.Sql($"""
                UPDATE "{table}"
                SET "CreatedAtUtc" = CAST(ROUND(unixepoch("CreatedAtUtc", 'subsec') * 1000) AS INTEGER)
                WHERE typeof("CreatedAtUtc") = 'text';
                """);
        }
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterColumn<DateTime>(
            name: "CreatedAtUtc",
            table: "Workflows",
            type: "TEXT",
            nullable: false,
            oldClrType: typeof(long),
            oldType: "INTEGER");

        migrationBuilder.AlterColumn<DateTime>(
            name: "CreatedAtUtc",
            table: "Projects",
            type: "TEXT",
            nullable: false,
            oldClrType: typeof(long),
            oldType: "INTEGER");

        foreach (var table in new[] { "Workflows", "Projects" })
        {
            migrationBuilder.Sql($"""
                UPDATE "{table}"
                SET "CreatedAtUtc" = strftime('%Y-%m-%d %H:%M:%f', CAST("CreatedAtUtc" AS INTEGER) / 1000.0, 'unixepoch')
                WHERE "CreatedAtUtc" NOT LIKE '%-%';
                """);
        }
    }
}
