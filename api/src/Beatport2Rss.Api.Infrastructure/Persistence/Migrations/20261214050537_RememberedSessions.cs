using System;

using Beatport2Rss.Common.EntityFrameworkCore.Extensions;

using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Beatport2Rss.Api.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261214050537_RememberedSessions : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "AbsoluteExpiresAt",
            schema: "api",
            table: "Sessions",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "IdleTimeoutInDays",
            schema: "api",
            table: "Sessions",
            type: "integer",
            nullable: true);

        migrationBuilder.UpdateView<ApiDbContext>("vwSessions", version: 2);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.UpdateView<ApiDbContext>("vwSessions", version: 1);

        migrationBuilder.DropColumn(
            name: "IdleTimeoutInDays",
            schema: "api",
            table: "Sessions");

        migrationBuilder.DropColumn(
            name: "AbsoluteExpiresAt",
            schema: "api",
            table: "Sessions");
    }
}
