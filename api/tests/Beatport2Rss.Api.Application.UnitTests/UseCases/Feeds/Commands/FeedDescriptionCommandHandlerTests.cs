using Beatport2Rss.Api.Application.Interfaces.Persistence.Repositories;
using Beatport2Rss.Api.Application.Interfaces.Services.Misc;
using Beatport2Rss.Api.Application.UseCases.Feeds.Commands;
using Beatport2Rss.Api.Domain.Feeds;
using Beatport2Rss.Common.Domain.Common;
using Beatport2Rss.Common.Domain.Feeds;
using Beatport2Rss.Common.Domain.Users;
using Beatport2Rss.Common.EntityFrameworkCore.Persistence.Interfaces;
using Beatport2Rss.Common.IntegrationEvents;
using Beatport2Rss.Common.IntegrationEvents.Feeds;
using Beatport2Rss.Common.Miscellaneous.Interfaces;

using Moq;

using Xunit;

namespace Beatport2Rss.Api.Application.UnitTests.UseCases.Feeds.Commands;

public sealed class FeedDescriptionCommandHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 10, 50, 0, TimeSpan.Zero);

    [Fact]
    public async Task CreateFeedCommandHandler_ShouldIncludeDescriptionInCreatedEvent()
    {
        var userId = UserId.Create(Guid.NewGuid());
        var feedName = FeedName.Create("Feed");
        var slug = Slug.Create("feed");
        const string description = "Feed description";

        var clock = new Mock<IClock>(MockBehavior.Strict);
        clock.SetupGet(value => value.UtcNow).Returns(Now);
        var slugGenerator = new Mock<ISlugGenerator>(MockBehavior.Strict);
        slugGenerator.Setup(value => value.Generate(feedName.Value)).Returns(slug);
        var feedRepository = new Mock<IFeedCommandRepository>(MockBehavior.Strict);
        feedRepository
            .Setup(value => value.ExistsAsync(userId, feedName, CancellationToken.None))
            .ReturnsAsync(false);
        feedRepository
            .Setup(value => value.AddAsync(It.IsAny<Feed>(), CancellationToken.None))
            .Returns(Task.CompletedTask);
        var outbox = new Mock<IIntegrationEventOutbox>();

        var handler = new CreateFeedCommandHandler(
            clock.Object,
            slugGenerator.Object,
            feedRepository.Object,
            outbox.Object,
            new Mock<IUnitOfWork>().Object);

        await handler.Handle(
            new CreateFeedCommand(userId, feedName.Value, null, description, true),
            CancellationToken.None);

        outbox.Verify(
            value => value.EnqueueAsync(
                It.Is<FeedCreated>(integrationEvent => integrationEvent.Description == description),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task UpdateFeedCommandHandler_ShouldIncludeDescriptionInUpdatedEvent()
    {
        var userId = UserId.Create(Guid.NewGuid());
        var feedSlug = Slug.Create("feed");
        var feed = Feed.Create(
            FeedId.Create(Guid.NewGuid()),
            Now,
            userId,
            FeedName.Create("Feed"),
            feedSlug,
            null,
            isActive: true,
            description: "Original description");
        const string description = "Updated description";

        var clock = new Mock<IClock>(MockBehavior.Strict);
        clock.SetupGet(value => value.UtcNow).Returns(Now);
        var feedRepository = new Mock<IFeedCommandRepository>(MockBehavior.Strict);
        feedRepository
            .Setup(value => value.LoadAsync(userId, feedSlug, CancellationToken.None))
            .ReturnsAsync(feed);
        feedRepository
            .Setup(value => value.ExistsExceptAsync(
                userId,
                FeedName.Create("Updated"),
                feed.Id,
                CancellationToken.None))
            .ReturnsAsync(false);
        feedRepository.Setup(value => value.Update(feed));
        var outbox = new Mock<IIntegrationEventOutbox>();

        var handler = new UpdateFeedCommandHandler(
            clock.Object,
            new Mock<ISlugGenerator>(MockBehavior.Strict).Object,
            feedRepository.Object,
            outbox.Object,
            new Mock<IUnitOfWork>().Object);

        await handler.Handle(
            new UpdateFeedCommand(userId, feedSlug, "Updated", null, description, true, false),
            CancellationToken.None);

        Assert.Equal(description, feed.Description);
        outbox.Verify(
            value => value.EnqueueAsync(
                It.Is<FeedUpdated>(integrationEvent => integrationEvent.Description == description),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task UpdateFeedStatusCommandHandler_ShouldRetainDescriptionInUpdatedEvent()
    {
        var userId = UserId.Create(Guid.NewGuid());
        var feedSlug = Slug.Create("feed");
        const string description = "Existing description";
        var feed = Feed.Create(
            FeedId.Create(Guid.NewGuid()),
            Now,
            userId,
            FeedName.Create("Feed"),
            feedSlug,
            null,
            isActive: true,
            description: description);

        var clock = new Mock<IClock>(MockBehavior.Strict);
        clock.SetupGet(value => value.UtcNow).Returns(Now);
        var feedRepository = new Mock<IFeedCommandRepository>(MockBehavior.Strict);
        feedRepository
            .Setup(value => value.LoadAsync(userId, feedSlug, CancellationToken.None))
            .ReturnsAsync(feed);
        feedRepository.Setup(value => value.Update(feed));
        var outbox = new Mock<IIntegrationEventOutbox>();

        var handler = new UpdateFeedStatusCommandHandler(
            clock.Object,
            feedRepository.Object,
            outbox.Object,
            new Mock<IUnitOfWork>().Object);

        await handler.Handle(
            new UpdateFeedStatusCommand(userId, feedSlug, false),
            CancellationToken.None);

        Assert.Equal(description, feed.Description);
        outbox.Verify(
            value => value.EnqueueAsync(
                It.Is<FeedUpdated>(integrationEvent => integrationEvent.Description == description),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }
}
