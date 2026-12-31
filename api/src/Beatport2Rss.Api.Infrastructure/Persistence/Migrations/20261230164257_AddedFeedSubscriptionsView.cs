using Beatport2Rss.Common.EntityFrameworkCore.Extensions;

using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Beatport2Rss.Api.Infrastructure.Persistence.Migrations;

public partial class _20261230164257_AddedFeedSubscriptionsView : Migration
{
    private const string FeedSubscriptionsViewName = "vwFeedSubscriptions";

    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateView<ApiDbContext>(FeedSubscriptionsViewName);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropView<ApiDbContext>(FeedSubscriptionsViewName);
    }
}
