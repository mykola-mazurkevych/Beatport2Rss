using Beatport2Rss.Builder.Application.Interfaces.Persistence.Repositories;
using Beatport2Rss.Builder.Application.Interfaces.Services;
using Beatport2Rss.Builder.Application.UseCases.Feeds.Commands;
using Beatport2Rss.Builder.Domain.Common;
using Beatport2Rss.Builder.Domain.Feeds;
using Beatport2Rss.Builder.Domain.Releases;
using Beatport2Rss.Builder.Domain.Subscriptions;
using Beatport2Rss.Builder.Domain.Tags;
using Beatport2Rss.Builder.Domain.Tracks;
using Beatport2Rss.Common.Domain.Beatport;
using Beatport2Rss.Common.Domain.Common;
using Beatport2Rss.Common.Domain.Feeds;
using Beatport2Rss.Common.Domain.Genres;
using Beatport2Rss.Common.Domain.Releases;
using Beatport2Rss.Common.Domain.Subscriptions;
using Beatport2Rss.Common.Domain.Tags;
using Beatport2Rss.Common.Domain.Users;
using Beatport2Rss.Common.EntityFrameworkCore.Persistence.Interfaces;
using Beatport2Rss.Common.Miscellaneous.Interfaces;

using Moq;

using Xunit;

namespace Beatport2Rss.Builder.Application.UnitTests.UseCases.Feeds.Commands;

public sealed class BuildRssFeedDocumentCommandHandlerTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task HandleAsync_ShouldGatherDependenciesAndCreateOrUpdateDocument(bool exists)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var now = DateTimeOffset.UtcNow;
        var createdAt = now.AddDays(-1);
        var feed = Feed.Create(
            FeedId.Create(Guid.NewGuid()),
            createdAt,
            UserId.Create(Guid.NewGuid()),
            FeedName.Create("Feed"),
            Slug.Create("feed"),
            null,
            null,
            FeedStatus.Active);
        var visibleTag = Tag.Create(TagId.Create(Guid.NewGuid()), createdAt, feed.UserId, TagName.Create("Visible"));
        var otherUserTagId = TagId.Create(Guid.NewGuid());
        var artist = CreateSubscription(SubscriptionType.Artist, 1);
        var remixer = CreateSubscription(SubscriptionType.Artist, 2);
        var label = CreateSubscription(SubscriptionType.Label, 3);
        artist.AddTag(visibleTag.Id);
        artist.AddTag(otherUserTagId);
        remixer.AddTag(visibleTag.Id);
        feed.AddSubscription(artist.Id);
        var releaseId = ReleaseId.Create(Guid.NewGuid());
        var trackId = TrackId.Create(Guid.NewGuid());
        var track = Track.Create(
            trackId,
            createdAt,
            releaseId,
            1,
            TrackName.Create("Track"),
            MixName.Create("Mix"),
            TimeSpan.FromMinutes(5),
            new Uri("https://example.com/sample.mp3"),
            GenreId.Create(Guid.NewGuid()),
            [TrackArtist.Create(trackId, artist.Id, ArtistType.Artist), TrackArtist.Create(trackId, remixer.Id, ArtistType.Remixer)]);
        Release[] releases =
        [
            Release.Create(
                releaseId,
                createdAt,
                BeatportId.Create(1),
                BeatportSlug.Create("release"),
                new Uri("https://www.beatport.com/release/test/1"),
                ReleaseName.Create("Release"),
                DateOnly.FromDateTime(now.UtcDateTime),
                label.Id,
                CatalogNumber.Create("CAT01"),
                new Uri("https://example.com/image.jpg"),
                1,
                null,
                [ReleaseArtist.Create(releaseId, artist.Id, ArtistType.Artist)],
                [track]),
        ];
        Subscription[] subscriptions = [artist, remixer, label];
        Tag[] tags = [visibleTag];
        var feeds = new Mock<IFeedCommandRepository>(MockBehavior.Strict);
        feeds.Setup(value => value.FindWithSubscriptionsAsync(feed.Id, cancellationToken)).ReturnsAsync(feed);
        var releaseRepository = new Mock<IReleaseCommandRepository>(MockBehavior.Strict);
        releaseRepository.Setup(value => value.FindAllAsync(
                It.Is<IReadOnlyCollection<SubscriptionId>>(ids => ids.Count == 1 && ids.Contains(artist.Id)), cancellationToken))
            .ReturnsAsync(releases);
        var subscriptionRepository = new Mock<ISubscriptionCommandRepository>(MockBehavior.Strict);
        subscriptionRepository.Setup(value => value.FindAllWithTagsAsync(
                It.Is<IEnumerable<SubscriptionId>>(ids => ids.ToHashSet().SetEquals(subscriptions.Select(subscription => subscription.Id))),
                cancellationToken))
            .ReturnsAsync(subscriptions);
        var tagRepository = new Mock<ITagCommandRepository>(MockBehavior.Strict);
        tagRepository.Setup(value => value.FindAllAsync(
            feed.UserId,
            It.Is<IEnumerable<TagId>>(ids => ids.ToHashSet().SetEquals(new[] { visibleTag.Id, otherUserTagId })),
            cancellationToken))
            .ReturnsAsync(tags);
        const string content = "<rss>generated</rss>";
        var generator = new Mock<IRssFeedDocumentContentGenerator>(MockBehavior.Strict);
        generator.Setup(value => value.GenerateAsync(feed, releases, subscriptions, tags, cancellationToken))
            .ReturnsAsync(content);
        var existing = exists ? RssFeedDocument.Create(feed.Id, createdAt, createdAt, "old") : null;
        var documents = new Mock<IRssFeedDocumentCommandRepository>(MockBehavior.Strict);
        documents.Setup(value => value.FindAsync(feed.Id, cancellationToken)).ReturnsAsync(existing);
        RssFeedDocument? added = null;
        documents.Setup(value => value.AddAsync(It.IsAny<RssFeedDocument>(), cancellationToken))
            .Callback<RssFeedDocument, CancellationToken>((document, _) => added = document)
            .ReturnsAsync((RssFeedDocument document, CancellationToken _) => document);
        var unitOfWork = new Mock<IUnitOfWork>(MockBehavior.Strict);
        unitOfWork.Setup(value => value.SaveChangesAsync(cancellationToken)).Returns(Task.CompletedTask);
        var clock = new Mock<IClock>(MockBehavior.Strict);
        clock.SetupGet(value => value.UtcNow).Returns(now);
        var handler = new BuildRssFeedDocumentCommandHandler(
            clock.Object,
            feeds.Object,
            releaseRepository.Object,
            subscriptionRepository.Object,
            documents.Object,
            tagRepository.Object,
            unitOfWork.Object,
            generator.Object);

        await handler.HandleAsync(new BuildRssFeedDocumentCommand(feed.Id.Value), cancellationToken);

        var result = exists ? existing : added;
        Assert.NotNull(result);
        Assert.Equal(feed.Id, result.Id);
        Assert.Equal(content, result.Content);
        Assert.Equal(now, result.GeneratedAt);
        Assert.Equal(exists ? createdAt : now, result.CreatedAt);
        documents.Verify(value => value.AddAsync(It.IsAny<RssFeedDocument>(), cancellationToken),
            exists ? Times.Never() : Times.Once());
        unitOfWork.Verify(value => value.SaveChangesAsync(cancellationToken), Times.Once);
        generator.VerifyAll();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public async Task BulkHandler_ShouldDispatchOneCommandPerFeed(int count)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var feedIds = Enumerable.Range(0, count).Select(_ => FeedId.Create(Guid.NewGuid())).ToArray();
        var feeds = new Mock<IFeedCommandRepository>(MockBehavior.Strict);
        feeds.Setup(value => value.FindAllFeedIdsAsync(cancellationToken)).ReturnsAsync(feedIds);
        var handler = new BuildRssFeedDocumentsCommandHandler(feeds.Object);

        var messages = await handler.HandleAsync(new BuildRssFeedDocumentsCommand(), cancellationToken);

        Assert.Equal(feedIds.Select(id => id.Value),
            messages.Select(message => Assert.IsType<BuildRssFeedDocumentCommand>(message).FeedId));
    }

    private static Subscription CreateSubscription(SubscriptionType type, int beatportId) =>
        Subscription.Create(
            SubscriptionId.Create(Guid.NewGuid()),
            DateTimeOffset.UtcNow,
            type,
            SubscriptionName.Create($"Subscription {beatportId}"),
            BeatportId.Create(beatportId));
}
