using Beatport2Rss.Builder.Domain.Feeds;
using Beatport2Rss.Common.Domain.Feeds;

namespace Beatport2Rss.Builder.Application.Interfaces.Persistence.Repositories;

public interface IRssFeedDocumentCommandRepository
{
    Task<RssFeedDocument?> FindAsync(FeedId feedId, CancellationToken cancellationToken = default);

    Task<RssFeedDocument> AddAsync(RssFeedDocument rssFeedDocument, CancellationToken cancellationToken = default);
}
