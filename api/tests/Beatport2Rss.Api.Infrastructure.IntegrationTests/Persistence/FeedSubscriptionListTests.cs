using System.Text.Json;

using Beatport2Rss.Api.Application;
using Beatport2Rss.Api.Application.Interfaces.Persistence.Repositories;
using Beatport2Rss.Api.Application.UseCases.Feeds.Queries;
using Beatport2Rss.Api.Domain.Feeds;
using Beatport2Rss.Api.Domain.Subscriptions;
using Beatport2Rss.Api.Domain.UserPlans;
using Beatport2Rss.Api.Domain.Users;
using Beatport2Rss.Api.Infrastructure.Extensions;
using Beatport2Rss.Api.Infrastructure.Persistence;
using Beatport2Rss.Api.Infrastructure.Persistence.Repositories;
using Beatport2Rss.Common.Beatport;
using Beatport2Rss.Common.Domain.Beatport;
using Beatport2Rss.Common.Domain.Common;
using Beatport2Rss.Common.Domain.Feeds;
using Beatport2Rss.Common.Domain.Subscriptions;
using Beatport2Rss.Common.Domain.Users;
using Beatport2Rss.Common.FluentResults.Errors;
using Beatport2Rss.Common.Pagination.EntityFrameworkCore;
using Beatport2Rss.Common.Pagination.Models;
using Beatport2Rss.Common.Testing;

using Mediator;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Npgsql;

using Xunit;

namespace Beatport2Rss.Api.Infrastructure.IntegrationTests.Persistence;

[Collection("PostgreSQL")]
public sealed class FeedSubscriptionListTests(PostgresFixture postgres)
{
    [Fact]
    public async Task List_PagesExistingMembershipsAndScopesResultsToTheRequestedOwnedFeed()
    {
        var connection = new NpgsqlConnectionStringBuilder(postgres.ConnectionString)
        {
            Database = $"feed_subscription_list_{Guid.NewGuid():N}",
            Pooling = false,
        };
        var options = new DbContextOptionsBuilder<ApiDbContext>().UseNpgsql(connection.ConnectionString).Options;
        await using var db = new ApiDbContext(options);
        var token = TestContext.Current.CancellationToken;
        const string previousMigration = "20261209220531_ExtendedFeedWithDescription";
        var migrator = db.GetService<IMigrator>();

        try
        {
            await migrator.MigrateAsync(previousMigration, token);
            var now = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);
            var owner = CreateUser(now, "owner@example.test");
            var other = CreateUser(now, "other@example.test");
            var feed = CreateFeed(owner, now, "my-feed");
            var emptyFeed = CreateFeed(owner, now, "empty-feed");
            var otherFeed = CreateFeed(other, now, "other-feed");
            var first = CreateSubscription(now, 1, SubscriptionType.Artist);
            var second = CreateSubscription(now.AddDays(-1), 2, SubscriptionType.Label);
            var unrelated = CreateSubscription(now, 3, SubscriptionType.Artist);
            var addedAt = now.AddMinutes(1);
            feed.AddSubscription(FeedSubscription.Create(feed.Id, second.Id, addedAt));
            feed.AddSubscription(FeedSubscription.Create(feed.Id, first.Id, addedAt));
            otherFeed.AddSubscription(FeedSubscription.Create(otherFeed.Id, unrelated.Id, now));
            otherFeed.AddSubscription(FeedSubscription.Create(otherFeed.Id, first.Id, now));
            db.Users.AddRange(owner, other);
            db.Subscriptions.AddRange(first, second, unrelated);
            db.Feeds.AddRange(feed, emptyFeed, otherFeed);
            await db.SaveChangesAsync(token);
            await db.Database.MigrateAsync(token);

            var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["BeatportOptions:WebBaseUri"] = "https://www.beatport.com/",
                ["EmailConfirmationOptions:IsEnabled"] = "false",
                ["EmailConfirmationOptions:LifetimeInHours"] = "24",
                ["EmailConfirmationOptions:From"] = "no-reply@example.test",
                ["EmailConfirmationOptions:Uri"] = "https://example.test/confirm-email",
            }).Build();
            await using var services = new ServiceCollection()
                .AddApplication(configuration)
                .AddBeatportClient(configuration)
                .AddPagination()
                .Configure<JsonSerializerOptions>(static options => options.Configure())
                .AddSingleton<IFeedQueryRepository>(
                    new FeedQueryRepository(db.FeedQueryModels.AsNoTracking(), db.FeedSubscriptionQueryModels.AsNoTracking()))
                .BuildServiceProvider();
            var mediator = services.GetRequiredService<IMediator>();
            var query = new ListFeedSubscriptionsQuery(owner.Id, feed.Slug, new CursorPaginationParameters(1, null, null));

            var firstPage = (await mediator.Send(query, token)).Value;
            var firstItem = Assert.Single(firstPage.Dtos);
            Assert.Equal(first.Id, firstItem.Id);
            Assert.Equal(addedAt, firstItem.AddedAt);
            Assert.Equal(new Uri("https://www.beatport.com/subscription-1/1"), firstItem.BeatportUri);
            Assert.Null(firstItem.Country);
            Assert.Equal(2, firstPage.Info.TotalItemsCount);
            Assert.NotNull(firstPage.Info.Next);

            var nextQuery = query with
            {
                Pagination = new CursorPaginationParameters(1, firstPage.Info.Next, null),
            };
            var secondPage = (await mediator.Send(nextQuery, token)).Value;
            Assert.Equal(second.Id, Assert.Single(secondPage.Dtos).Id);
            Assert.Null(secondPage.Info.Next);
            Assert.NotNull(secondPage.Info.Previous);

            var previousQuery = query with
            {
                Pagination = new CursorPaginationParameters(1, null, secondPage.Info.Previous),
            };
            var previousPage = (await mediator.Send(previousQuery, token)).Value;
            Assert.Equal(first.Id, Assert.Single(previousPage.Dtos).Id);

            var empty = (await mediator.Send(query with { FeedSlug = emptyFeed.Slug }, token)).Value;
            Assert.Empty(empty.Dtos);
            Assert.Equal(0, empty.Info.TotalItemsCount);
            var otherFeedResult = await mediator.Send(query with { FeedSlug = otherFeed.Slug }, token);
            Assert.IsType<NotFoundError>(Assert.Single(otherFeedResult.Errors));
            var missingFeedResult = await mediator.Send(query with { FeedSlug = Slug.Create("missing-feed") }, token);
            Assert.IsType<NotFoundError>(Assert.Single(missingFeedResult.Errors));

            await migrator.MigrateAsync(previousMigration, token);
            var viewExists = await db.Database.SqlQueryRaw<bool>(
                """SELECT to_regclass('api."vwFeedSubscriptions"') IS NOT NULL AS "Value" """).SingleAsync(token);
            Assert.False(viewExists);
            var membershipCount = await db.Database.SqlQueryRaw<int>(
                """SELECT count(*)::integer AS "Value" FROM api."FeedSubscriptions" """).SingleAsync(token);
            Assert.Equal(4, membershipCount);
        }
        finally
        {
            await db.Database.EnsureDeletedAsync(CancellationToken.None);
        }
    }

    private static User CreateUser(DateTimeOffset now, string email) =>
        User.Create(
            UserId.Create(Guid.CreateVersion7()),
            now,
            EmailAddress.Create(email),
            PasswordHash.Create("hash"),
            null,
            null,
            UserStatus.Active,
            null,
            UserPlanIds.Demo);

    private static Feed CreateFeed(User owner, DateTimeOffset now, string slug) =>
        Feed.Create(FeedId.Create(Guid.CreateVersion7()), now, owner.Id, FeedName.Create(slug), Slug.Create(slug), null, null, true);

    private static Subscription CreateSubscription(DateTimeOffset createdAt, int number, SubscriptionType type)
    {
        var slug = $"subscription-{number}";
        var id = SubscriptionId.Create(new Guid(number, 0, 0, new byte[8]));
        return Subscription.Create(
            id,
            createdAt,
            type,
            SubscriptionName.Create(slug),
            Slug.Create(slug),
            BeatportId.Create(number),
            BeatportSlug.Create(slug),
            new Uri("https://images.example.test/cover.jpg"),
            null,
            null,
            null);
    }
}
