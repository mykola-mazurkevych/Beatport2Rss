using System.Text.Json;

using Beatport2Rss.Api.Application.ReadModels.Tags;
using Beatport2Rss.Api.Domain.Tags;
using Beatport2Rss.Api.Domain.UserPlans;
using Beatport2Rss.Api.Domain.Users;
using Beatport2Rss.Api.Infrastructure.Extensions;
using Beatport2Rss.Api.Infrastructure.Persistence;
using Beatport2Rss.Api.Infrastructure.Persistence.Repositories;
using Beatport2Rss.Api.Infrastructure.Services.Querying.Paging;
using Beatport2Rss.Api.Infrastructure.Services.Querying.Search;
using Beatport2Rss.Common.Domain.Common;
using Beatport2Rss.Common.Domain.Tags;
using Beatport2Rss.Common.Domain.Users;
using Beatport2Rss.Common.EntityFrameworkCore.Extensions;
using Beatport2Rss.Common.Pagination;
using Beatport2Rss.Common.Pagination.EntityFrameworkCore;
using Beatport2Rss.Common.Testing;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;

using Npgsql;

using Xunit;

namespace Beatport2Rss.Api.Infrastructure.IntegrationTests.Persistence;

[Collection("PostgreSQL")]
public sealed class TagSearchTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Search_FiltersByOwnerAndLiteralNameBeforePaging()
    {
        var connection = new NpgsqlConnectionStringBuilder(postgres.ConnectionString)
        {
            Database = $"tag_search_test_{Guid.NewGuid():N}",
            Pooling = false,
        };
        var options = new DbContextOptionsBuilder<ApiDbContext>().UseNpgsql(connection.ConnectionString).Options;
        await using var db = new ApiDbContext(options);
        var token = TestContext.Current.CancellationToken;
        await db.Database.EnsureCreatedAsync(token);
        try
        {
            var migration = new MigrationBuilder("Npgsql.EntityFrameworkCore.PostgreSQL");
            migration.CreateView<ApiDbContext>("vwTags");
            var sql = Assert.IsType<SqlOperation>(Assert.Single(migration.Operations)).Sql;
            await db.Database.ExecuteSqlRawAsync(sql, token);

            var now = DateTimeOffset.UtcNow;
            var owner = UserId.Create(Guid.CreateVersion7());
            var other = UserId.Create(Guid.CreateVersion7());
            db.UserPlans.Add(UserPlan.Create(UserPlanIds.Demo, now, UserPlanName.Create("Demo"), 1, 10, false));
            db.Users.AddRange(CreateUser(owner, now, "one@example.test"), CreateUser(other, now, "two@example.test"));
            db.Tags.AddRange(
                CreateTag(owner, now, "Unrelated", "progressive-unrelated"),
                CreateTag(owner, now.AddMinutes(1), "House_One", "house-one"),
                CreateTag(owner, now.AddMinutes(2), "Progressive HOUSE_Two", "house-two"),
                CreateTag(owner, now.AddMinutes(3), "House Other", "house-other"),
                CreateTag(other, now, "House_Three", "house-three"));
            await db.SaveChangesAsync(token);

            var jsonOptions = new JsonSerializerOptions();
            jsonOptions.Configure();
            var pages = new PageBuilder(new CursorEncoder(Microsoft.Extensions.Options.Options.Create(jsonOptions)));
            var query = new TagQueryRepository(db.TagQueryModels.AsNoTracking())
                .GetTagPaginableReadModelsAsQueryable(owner);
            var search = new PostgreSqlSearchBuilder();
            Assert.Same(query, search.Apply(query, "progressive"));
            var multiFieldMatches = await search.Apply(query, "progressive", tag => tag.Name, tag => tag.Slug)
                .OrderBy(tag => tag.CreatedAt)
                .ToListAsync(token);
            Assert.Equal(["Unrelated", "Progressive HOUSE_Two"], multiFieldMatches.Select(tag => tag.Name.Value));

            var matches = search.Apply(query, " house_ ", tag => tag.Name);
            var first = await pages.BuildAsync<TagPaginableReadModel, TagId>(matches, new PaginationParameters(1, null, null), token);
            Assert.Equal(2, first.Info.TotalItemsCount);
            Assert.Equal("House_One", Assert.Single(first.Dtos).Name.Value);
            Assert.NotNull(first.Info.Next);

            var second = await pages.BuildAsync<TagPaginableReadModel, TagId>(matches, new PaginationParameters(1, first.Info.Next, null), token);
            Assert.Equal("Progressive HOUSE_Two", Assert.Single(second.Dtos).Name.Value);
            Assert.Null(second.Info.Next);
            Assert.NotNull(second.Info.Previous);

            var previous = await pages.BuildAsync<TagPaginableReadModel, TagId>(matches, new PaginationParameters(1, null, second.Info.Previous), token);
            Assert.Equal("House_One", Assert.Single(previous.Dtos).Name.Value);
        }
        finally
        {
            await db.Database.EnsureDeletedAsync(CancellationToken.None);
        }
    }

    private static User CreateUser(UserId id, DateTimeOffset now, string email) =>
        User.Create(id, now, EmailAddress.Create(email), PasswordHash.Create("hash"), null, null, UserStatus.Pending, null, UserPlanIds.Demo);

    private static Tag CreateTag(UserId owner, DateTimeOffset now, string name, string slug) =>
        Tag.Create(TagId.Create(Guid.CreateVersion7()), now, owner, TagName.Create(name), Slug.Create(slug));
}
