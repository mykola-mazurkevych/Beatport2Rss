using Beatport2Rss.Api.Infrastructure.Persistence;
using Beatport2Rss.Common.EntityFrameworkCore.Extensions;

using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Beatport2Rss.Api.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RestoredViews : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateView<ApiDbContext>("vwUsers");
            migrationBuilder.CreateView<ApiDbContext>("vwTags");
            migrationBuilder.CreateView<ApiDbContext>("vwFeeds");
            migrationBuilder.CreateView<ApiDbContext>("vwSessions");
            migrationBuilder.CreateView<ApiDbContext>("vwSubscriptions");
            migrationBuilder.CreateView<ApiDbContext>("vwSubscriptionTags");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropView<ApiDbContext>("vwSubscriptionTags");
            migrationBuilder.DropView<ApiDbContext>("vwSubscriptions");
            migrationBuilder.DropView<ApiDbContext>("vwSessions");
            migrationBuilder.DropView<ApiDbContext>("vwFeeds");
            migrationBuilder.DropView<ApiDbContext>("vwTags");
            migrationBuilder.DropView<ApiDbContext>("vwUsers");
        }
    }
}
