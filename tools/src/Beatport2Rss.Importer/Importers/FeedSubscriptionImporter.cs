using Beatport2Rss.Api.Application.UseCases.Feeds.Commands;
using Beatport2Rss.Common.Domain.Beatport;
using Beatport2Rss.Common.Domain.Feeds;
using Beatport2Rss.Common.Domain.Subscriptions;
using Beatport2Rss.Common.FluentResults.Extensions;
using Beatport2Rss.Importer.Interfaces;

using Light.GuardClauses.FrameworkExtensions;

using Microsoft.EntityFrameworkCore;

using Mediator;
using Spectre.Console;

using ApiFeed = Beatport2Rss.Api.Domain.Feeds.Feed;
using ApiSubscription = Beatport2Rss.Api.Domain.Subscriptions.Subscription;

namespace Beatport2Rss.Importer.Importers;

internal sealed class FeedSubscriptionImporter(
    IQueryable<ApiFeed> apiFeedsAsQueryable,
    IQueryable<ApiSubscription> apiSubscriptionsAsQueryable,
    IMediator mediator) :
    ImporterBase,
    IImporter
{
    public int ImportGroup => 2;

    public async Task ImportAsync(ImportContext context, CancellationToken cancellationToken = default)
    {
        var feedSubscriptionModels = await LoadAsync(context, cancellationToken);
        await CreateAsync(context, feedSubscriptionModels, cancellationToken);
    }

    private static async Task<IReadOnlyCollection<FeedSubscriptionModel>> LoadAsync(
        ImportContext context,
        CancellationToken cancellationToken)
    {
        var feedSubscriptionModels = await LoadLegacyDataAsync<FeedSubscriptionModel>(
            context.LegacyDatabaseConnectionString,
            commandText:
            """
            SELECT DISTINCT F.Name AS FeedName, S.BeatportId, S.Type
            FROM FeedSubscriptions AS FS
                INNER JOIN Feeds AS F
                    ON F.Id = FS.FeedId
                INNER JOIN Subscriptions AS S
                    ON S.Id = FS.SubscriptionId
            WHERE F.UserId = @userId
            """,
            userId: context.SourceUserId,
            cancellationToken);

        return feedSubscriptionModels.AsReadOnlyList();
    }

    private async Task CreateAsync(
        ImportContext context,
        IReadOnlyCollection<FeedSubscriptionModel> feedSubscriptionModels,
        CancellationToken cancellationToken)
    {
        var feedsByName = await apiFeedsAsQueryable
            .Where(feed => feed.UserId == context.DestinationUserId)
            .Select(feed => new { feed.Name, feed.Slug })
            .ToDictionaryAsync(feed => feed.Name, feed => feed.Slug, cancellationToken);
        var subscriptions = await apiSubscriptionsAsQueryable
            .Select(subscription => new
            {
                subscription.Type,
                subscription.BeatportId,
                subscription.Id,
                subscription.Slug,
            })
            .ToDictionaryAsync(
                subscription => (subscription.Type, subscription.BeatportId),
                cancellationToken);
        var existingFeedSubscriptions = await apiFeedsAsQueryable
            .Where(feed => feed.UserId == context.DestinationUserId)
            .SelectMany(feed => feed.Subscriptions.Select(feedSubscription => new { FeedSlug = feed.Slug, feedSubscription.SubscriptionId, }))
            .ToListAsync(cancellationToken);
        var existingFeedSubscriptionKeys = existingFeedSubscriptions
            .Select(feedSubscription => (feedSubscription.FeedSlug, feedSubscription.SubscriptionId))
            .ToHashSet();

        foreach (var feedSubscriptionModel in feedSubscriptionModels)
        {
            var feedName = FeedName.Create(feedSubscriptionModel.FeedName);
            var feedSlug = feedsByName[feedName];

            var subscriptionType = Enum.Parse<SubscriptionType>(feedSubscriptionModel.Type);
            var beatportId = BeatportId.Create(feedSubscriptionModel.BeatportId);
            var subscription = subscriptions[(subscriptionType, beatportId)];

            if (!existingFeedSubscriptionKeys.Add((feedSlug, subscription.Id)))
            {
                continue;
            }

            var command = new CreateFeedSubscriptionCommand(context.DestinationUserId, feedSlug, subscription.Slug);
            var result = await mediator.Send(command, cancellationToken);
            if (result.IsFailed)
            {
                AnsiConsole.WriteLine(result.Error.Message);
            }
        }
    }

    private sealed record FeedSubscriptionModel(string FeedName, int BeatportId, string Type);
}