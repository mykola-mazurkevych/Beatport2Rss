using Beatport2Rss.Builder.Application.Interfaces.Persistence.Repositories;
using Beatport2Rss.Builder.Application.Interfaces.Services;
using Beatport2Rss.Builder.Domain.Feeds;
using Beatport2Rss.Builder.Domain.Releases;
using Beatport2Rss.Common.Domain.Feeds;
using Beatport2Rss.Common.Domain.Subscriptions;
using Beatport2Rss.Common.EntityFrameworkCore.Persistence.Interfaces;
using Beatport2Rss.Common.Miscellaneous.Interfaces;

namespace Beatport2Rss.Builder.Application.UseCases.Feeds.Commands;

public sealed record BuildRssFeedDocumentCommand(Guid FeedId);

public sealed class BuildRssFeedDocumentCommandHandler(
    IClock clock,
    IFeedCommandRepository feedCommandRepository,
    IReleaseCommandRepository releaseCommandRepository,
    ISubscriptionCommandRepository subscriptionCommandRepository,
    IRssFeedDocumentCommandRepository rssFeedDocumentCommandRepository,
    ITagCommandRepository tagCommandRepository,
    IUnitOfWork unitOfWork,
    IRssFeedDocumentContentGenerator rssFeedDocumentContentGenerator)
{
    public async Task HandleAsync(
        BuildRssFeedDocumentCommand command,
        CancellationToken cancellationToken = default)
    {
        var feedId = FeedId.Create(command.FeedId);
        var feed = await feedCommandRepository.FindWithSubscriptionsAsync(feedId, cancellationToken);

        if (feed is null)
        {
            return;
        }

        var subscriptionIds = feed.Subscriptions
            .Select(feedSubscription => feedSubscription.SubscriptionId)
            .ToHashSet();

        var releases = await releaseCommandRepository.FindAllAsync(subscriptionIds, cancellationToken);

        subscriptionIds.UnionWith(releases
            .SelectMany<Release, SubscriptionId>(release =>
            [
                release.LabelId,
                .. release.Artists.Select(releaseArtist => releaseArtist.ArtistId),
            ]));
        subscriptionIds.UnionWith(releases
            .SelectMany(release => release.Tracks)
            .SelectMany(track => track.Artists)
            .Select(trackArtist => trackArtist.ArtistId));

        var subscriptions = await subscriptionCommandRepository.FindAllWithTagsAsync(subscriptionIds, cancellationToken);

        var tagIds = subscriptions
            .SelectMany(subscription => subscription.Tags)
            .Select(subscriptionTag => subscriptionTag.TagId)
            .ToHashSet();

        var tags = await tagCommandRepository.FindAllAsync(feed.UserId, tagIds, cancellationToken);

        var content = await rssFeedDocumentContentGenerator.GenerateAsync(feed, releases, subscriptions, tags, cancellationToken);

        var rssFeedDocument = await rssFeedDocumentCommandRepository.FindAsync(feedId, cancellationToken);
        var generatedAt = clock.UtcNow;
        if (rssFeedDocument is null)
        {
            rssFeedDocument = RssFeedDocument.Create(feedId, createdAt: generatedAt, generatedAt, content);
            await rssFeedDocumentCommandRepository.AddAsync(rssFeedDocument, cancellationToken);
        }
        else
        {
            rssFeedDocument.UpdateContent(generatedAt, content);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
    }
}
