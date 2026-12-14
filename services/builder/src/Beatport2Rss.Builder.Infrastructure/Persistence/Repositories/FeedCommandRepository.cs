using Beatport2Rss.Builder.Application.Interfaces.Persistence.Repositories;
using Beatport2Rss.Builder.Domain.Feeds;
using Beatport2Rss.Common.Domain.Feeds;
using Beatport2Rss.Common.EntityFrameworkCore.Persistence.Repositories;

using Microsoft.EntityFrameworkCore;

namespace Beatport2Rss.Builder.Infrastructure.Persistence.Repositories;

internal sealed class FeedCommandRepository(DbSet<Feed> feeds) :
    CommandRepository<Feed, FeedId>(feeds),
    IFeedCommandRepository
{
    private readonly DbSet<Feed> _feeds = feeds;

    public Task<Feed?> FindWithSubscriptionsAsync(FeedId feedId, CancellationToken cancellationToken = default) =>
        _feeds
            .Include(feed => feed.Subscriptions)
            .SingleOrDefaultAsync(
                feed => feed.Id == feedId,
                cancellationToken);

    public async Task<IEnumerable<FeedId>> FindAllFeedIdsAsync(CancellationToken cancellationToken = default) =>
        await _feeds.Select(feed => feed.Id).ToListAsync(cancellationToken);
}
