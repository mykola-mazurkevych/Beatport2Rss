using Beatport2Rss.Builder.Domain.Feeds;
using Beatport2Rss.Builder.Domain.Releases;
using Beatport2Rss.Builder.Domain.Subscriptions;
using Beatport2Rss.Builder.Domain.Tags;

namespace Beatport2Rss.Builder.Application.Interfaces.Services;

public interface IRssFeedDocumentContentGenerator
{
    Task<string> GenerateAsync(
        Feed feed,
        IEnumerable<Release> releases,
        IEnumerable<Subscription> subscriptions,
        IEnumerable<Tag> tags,
        CancellationToken cancellationToken = default);
}
