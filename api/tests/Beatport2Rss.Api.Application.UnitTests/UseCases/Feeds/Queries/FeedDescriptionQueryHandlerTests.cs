using Beatport2Rss.Api.Application.Interfaces.Persistence.Repositories;
using Beatport2Rss.Api.Application.ReadModels.Feeds;
using Beatport2Rss.Api.Application.UseCases.Feeds.Queries;
using Beatport2Rss.Common.Domain.Common;
using Beatport2Rss.Common.Domain.Feeds;
using Beatport2Rss.Common.Domain.Users;

using Moq;

using Xunit;

namespace Beatport2Rss.Api.Application.UnitTests.UseCases.Feeds.Queries;

public sealed class FeedDescriptionQueryHandlerTests
{
    [Fact]
    public async Task GetFeedQueryHandler_ShouldIncludeDescriptionInDto()
    {
        var userId = UserId.Create(Guid.NewGuid());
        var feedSlug = Slug.Create("feed");
        const string description = "Feed description";
        var feedDetails = new FeedDetailsReadModel(
            FeedId.Create(Guid.NewGuid()),
            FeedName.Create("Feed"),
            feedSlug,
            null,
            true,
            DateTimeOffset.UtcNow,
            0,
            description);
        var feedQueryRepository = new Mock<IFeedQueryRepository>(MockBehavior.Strict);
        feedQueryRepository
            .Setup(value => value.LoadFeedDetailsAsync(userId, feedSlug, CancellationToken.None))
            .ReturnsAsync(feedDetails);
        var handler = new GetFeedQueryHandler(feedQueryRepository.Object);

        var result = await handler.Handle(new GetFeedQuery(userId, feedSlug), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(description, result.Value.Description);
    }
}
