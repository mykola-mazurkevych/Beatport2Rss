using Beatport2Rss.Api.Application.UseCases.Feeds.Commands;
using Beatport2Rss.Api.Domain.Feeds;
using Beatport2Rss.Api.Domain.Subscriptions;
using Beatport2Rss.Common.Domain.Beatport;
using Beatport2Rss.Common.Domain.Feeds;
using Beatport2Rss.Common.Domain.Subscriptions;
using Beatport2Rss.Importer.Interfaces;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Beatport2Rss.Importer.Importers;

internal sealed class FeedSubscriptionImporter(
    IQueryable<Feed> feedsAsQueryable,
    IQueryable<Subscription> subscriptionsAsQueryable,
    IServiceScopeFactory scopeFactory) :
    ImporterBase(scopeFactory),
    IImporter
{
    public int ImportGroup => 2;

    public async Task ImportAsync(ImportContext context, CancellationToken cancellationToken = default)
    {
        var feedSubscriptionModels = await LoadLegacyDataAsync<FeedSubscriptionModel>(
            context.LegacyDatabaseConnectionString,
            commandText:
            """
            SELECT
                F.Name AS FeedName,
                S.Type AS SubscriptionType,
                CAST(S.BeatportId as int) AS BeatportId
            FROM FeedSubscriptions AS FS
                INNER JOIN Feeds AS F
                    ON F.Id = FS.FeedId
                INNER JOIN Subscriptions AS S
                    ON S.Id = FS.SubscriptionId
            WHERE F.UserId = @userId
            """,
            userId: context.SourceUserId,
            cancellationToken);

        var feedNames = feedSubscriptionModels
            .Select(feedSubscriptionModel => FeedName.Create(feedSubscriptionModel.FeedName))
            .ToList();
        var feeds = await feedsAsQueryable
            .Where(feed =>
                feed.UserId == context.DestinationUserId &&
                feedNames.Contains(feed.Name))
            .ToDictionaryAsync(
                feed => feed.Name,
                cancellationToken);

        var beatportIds = feedSubscriptionModels
            .Select(feedSubscriptionModel => BeatportId.Create(feedSubscriptionModel.BeatportId))
            .ToList();
        var subscriptions = await subscriptionsAsQueryable
            .Where(subscription => beatportIds.Contains(subscription.BeatportId))
            .ToDictionaryAsync(
                subscription => (subscription.Type, subscription.BeatportId),
                cancellationToken);

        foreach (var feedSubscriptionModel in feedSubscriptionModels)
        {
            var feedName = FeedName.Create(feedSubscriptionModel.FeedName);
            var feed = feeds[feedName];

            var subscriptionType = Enum.Parse<SubscriptionType>(feedSubscriptionModel.SubscriptionType);
            var beatportId = BeatportId.Create(feedSubscriptionModel.BeatportId);
            var subscription = subscriptions[(subscriptionType, beatportId)];

            var command = new CreateFeedSubscriptionCommand(
                context.DestinationUserId,
                feed.Slug,
                subscription.Slug);
            var result = await SendAsync(command, cancellationToken);
            LogResult(result);
        }
    }

    private sealed record FeedSubscriptionModel(string FeedName, string SubscriptionType, int BeatportId);
}
