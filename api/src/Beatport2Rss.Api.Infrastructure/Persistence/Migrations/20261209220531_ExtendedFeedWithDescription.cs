using Beatport2Rss.Common.EntityFrameworkCore.Extensions;

using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Beatport2Rss.Api.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261209220531_ExtendedFeedWithDescription : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "Description",
            schema: "api",
            table: "Feeds",
            type: "text",
            nullable: true);

        migrationBuilder.UpdateView<ApiDbContext>("vwFeeds", version: 2);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.UpdateView<ApiDbContext>("vwFeeds", version: 1);

        migrationBuilder.DropColumn(
            name: "Description",
            schema: "api",
            table: "Feeds");
    }
}
