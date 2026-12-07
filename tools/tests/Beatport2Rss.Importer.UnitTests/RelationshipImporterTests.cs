using Beatport2Rss.Api.Application.UseCases.Feeds.Commands;
using Beatport2Rss.Api.Application.UseCases.Subscriptions.Commands;
using Beatport2Rss.Api.Domain.Feeds;
using Beatport2Rss.Api.Domain.Subscriptions;
using Beatport2Rss.Api.Domain.Tags;
using Beatport2Rss.Api.Infrastructure.Persistence;
using Beatport2Rss.Common.Domain.Beatport;
using Beatport2Rss.Common.Domain.Common;
using Beatport2Rss.Common.Domain.Feeds;
using Beatport2Rss.Common.Domain.Subscriptions;
using Beatport2Rss.Common.Domain.Tags;
using Beatport2Rss.Common.Domain.Users;
using Beatport2Rss.Common.FluentResults.Errors;
using Beatport2Rss.Importer.Importers;

using FluentResults;

using Mediator;

using Microsoft.EntityFrameworkCore;

using Moq;

using Xunit;

namespace Beatport2Rss.Importer.UnitTests;

public sealed class RelationshipImporterTests
{
    [Fact]
    public async Task FeedRelationships_SkipMissingSubscriptionsAndSendExistingOnesToApi()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var database = CreateDatabase();
        var context = CreateContext();
        var feed = Feed.Create(
            FeedId.Create(Guid.NewGuid()), DateTimeOffset.UtcNow, context.DestinationUserId,
            FeedName.Create("House"), Slug.Create("house"), null, true);
        var subscription = CreateSubscription();
        feed.AddSubscription(subscription.Id);
        database.Feeds.Add(feed);
        database.Subscriptions.Add(subscription);
        await database.SaveChangesAsync(cancellationToken);

        var mediator = new Mock<IMediator>(MockBehavior.Strict);
        var command = new CreateFeedSubscriptionCommand(context.DestinationUserId, feed.Slug, subscription.Slug);
        mediator.Setup(value => value.Send(command, cancellationToken))
            .ReturnsAsync(Result.Fail(new ConflictError("Already linked")));
        var importer = new FeedSubscriptionImporter(database.Feeds, database.Subscriptions, mediator.Object);

        await importer.CreateAsync(context,
        [
            new("house", 42, "Artist"),
            new("House", 99, "Artist"),
            new("Missing", 42, "Artist"),
        ], cancellationToken);

        mediator.Verify(value => value.Send(command, cancellationToken), Times.Once);
        mediator.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task TagRelationships_SkipMissingSubscriptionsAndSendExistingOnesToApi()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var database = CreateDatabase();
        var context = CreateContext();
        var tag = Tag.Create(
            TagId.Create(Guid.NewGuid()), DateTimeOffset.UtcNow, context.DestinationUserId,
            TagName.Create("Techno"), Slug.Create("techno"));
        var subscription = CreateSubscription();
        subscription.AddTag(tag.Id);
        database.Tags.Add(tag);
        database.Subscriptions.Add(subscription);
        await database.SaveChangesAsync(cancellationToken);

        var mediator = new Mock<IMediator>(MockBehavior.Strict);
        var command = new CreateSubscriptionTagCommand(context.DestinationUserId, subscription.Slug, tag.Slug);
        mediator.Setup(value => value.Send(command, cancellationToken))
            .ReturnsAsync(Result.Fail(new ConflictError("Already linked")));
        var importer = new SubscriptionTagImporter(database.Subscriptions, database.Tags, mediator.Object);

        await importer.CreateAsync(context,
        [
            new("techno", 42, "Artist"),
            new("Techno", 99, "Artist"),
            new("Missing", 42, "Artist"),
        ], cancellationToken);

        mediator.Verify(value => value.Send(command, cancellationToken), Times.Once);
        mediator.VerifyNoOtherCalls();
    }

    private static ApiDbContext CreateDatabase() =>
        new(new DbContextOptionsBuilder<ApiDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    private static ImportContext CreateContext() =>
        new()
        {
            LegacyDatabaseConnectionString = "not-used",
            SourceUserId = Guid.NewGuid(),
            DestinationUserId = UserId.Create(Guid.NewGuid()),
        };

    private static Subscription CreateSubscription() =>
        Subscription.Create(
            SubscriptionId.Create(Guid.NewGuid()), DateTimeOffset.UtcNow,
            SubscriptionType.Artist, SubscriptionName.Create("Artist"), Slug.Create("artist"),
            BeatportId.Create(42), BeatportSlug.Create("artist"),
            new Uri("https://example.test/image"), null, null, null);
}
