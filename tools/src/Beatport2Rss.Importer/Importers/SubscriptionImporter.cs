using Beatport2Rss.Collector.Application.UseCases.Subscriptions.Commands;
using Beatport2Rss.Common.Domain.Beatport;
using Beatport2Rss.Common.Domain.Subscriptions;
using Beatport2Rss.Importer.Interfaces;

using Microsoft.EntityFrameworkCore;

using Spectre.Console;

using Wolverine;

using ApiSubscription = Beatport2Rss.Api.Domain.Subscriptions.Subscription;
using BuilderSubscription = Beatport2Rss.Builder.Domain.Subscriptions.Subscription;
using CollectorSubscription = Beatport2Rss.Collector.Domain.Subscriptions.Subscription;

namespace Beatport2Rss.Importer.Importers;

internal sealed class SubscriptionImporter(
    IQueryable<CollectorSubscription> collectorSubscriptions,
    IQueryable<ApiSubscription> apiSubscriptions,
    IQueryable<BuilderSubscription> builderSubscriptions,
    IMessageBus messageBus) :
    ImporterBase,
    IImporter
{
    public int ImportGroup => 1;

    public async Task ImportAsync(ImportContext context, CancellationToken cancellationToken = default)
    {
        var (subscriptionModels, existingSubscriptions) = await LoadAsync(context, cancellationToken);
        var subscriptions = await CreateAsync(subscriptionModels, existingSubscriptions, cancellationToken);
        await MonitorAsync(subscriptions, cancellationToken);
    }

    private async Task<(IReadOnlyCollection<SubscriptionModel>, IReadOnlySet<(SubscriptionType, BeatportId)>)> LoadAsync(
        ImportContext context,
        CancellationToken cancellationToken)
    {
        var getSubscriptionModelsTask = LoadLegacyDataAsync<SubscriptionModel>(
            context.LegacyDatabaseConnectionString,
            commandText: """
                SELECT subscription.BeatportId, subscription.Type
                FROM Subscriptions AS subscription
                WHERE EXISTS (
                    SELECT 1
                    FROM FeedSubscriptions AS feedSubscription
                    INNER JOIN Feeds AS feed ON feed.Id = feedSubscription.FeedId
                    WHERE feedSubscription.SubscriptionId = subscription.Id
                        AND feed.UserId = @userId
                )
                OR EXISTS (
                    SELECT 1
                    FROM TagSubscriptions AS tagSubscription
                    INNER JOIN Tags AS tag ON tag.Id = tagSubscription.TagId
                    WHERE tagSubscription.SubscriptionId = subscription.Id
                        AND tag.UserId = @userId
                )
                """,
            userId: context.SourceUserId,
            cancellationToken);
        var getExistingSubscriptionsTask = collectorSubscriptions
            .Select(subscription => new { subscription.Type, subscription.BeatportId })
            .ToListAsync(cancellationToken);

        await Task.WhenAll(getSubscriptionModelsTask, getExistingSubscriptionsTask);

        var subscriptionModels = (await getSubscriptionModelsTask).ToList().AsReadOnly();
        var existingSubscriptions = (await getExistingSubscriptionsTask)
            .Select(subscription => (subscription.Type, subscription.BeatportId))
            .ToHashSet();

        return (subscriptionModels, existingSubscriptions);
    }

    private async Task<IReadOnlySet<(SubscriptionType, BeatportId)>> CreateAsync(
        IReadOnlyCollection<SubscriptionModel> subscriptionModels,
        IReadOnlySet<(SubscriptionType, BeatportId)> existingSubscriptions,
        CancellationToken cancellationToken)
    {
        var subscriptions = new HashSet<(SubscriptionType, BeatportId)>();
        foreach (var subscriptionModel in subscriptionModels)
        {
            if (!Enum.TryParse<SubscriptionType>(subscriptionModel.Type, ignoreCase: true, out var type) ||
                !Enum.IsDefined(type))
            {
                throw new InvalidDataException($"Subscription type '{subscriptionModel.Type}' is not supported.");
            }

            var beatportId = BeatportId.Create(subscriptionModel.BeatportId);
            if (existingSubscriptions.Contains((type, beatportId)))
            {
                AnsiConsole.WriteLine($"Subscription '{type} {beatportId}' already exists");
                continue;
            }

            await messageBus.InvokeAsync(new CreateSubscriptionCommand(type, beatportId.Value), cancellationToken);
            subscriptions.Add((type, beatportId));
        }

        return subscriptions;
    }

    private async Task MonitorAsync(
        IReadOnlySet<(SubscriptionType, BeatportId)> subscriptions,
        CancellationToken cancellationToken)
    {
        if (subscriptions.Count == 0)
        {
            return;
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(MonitorTimeout);
        var timeoutToken = timeout.Token;
        var beatportIds = subscriptions.Select(subscription => subscription.Item2).ToArray();

        while (true)
        {
            var collectorResults = await collectorSubscriptions
                .Where(subscription => beatportIds.Contains(subscription.BeatportId))
                .Select(subscription => new { subscription.Id, subscription.Type, subscription.BeatportId })
                .ToListAsync(timeoutToken);
            var subscriptionIds = collectorResults
                .Where(subscription => subscriptions.Contains((subscription.Type, subscription.BeatportId)))
                .Select(subscription => subscription.Id)
                .ToList();

            if (subscriptionIds.Count == subscriptions.Count)
            {
                var apiCountTask = apiSubscriptions
                    .Where(subscription => subscriptionIds.Contains(subscription.Id))
                    .CountAsync(timeoutToken);
                var builderCountTask = builderSubscriptions
                    .Where(subscription => subscriptionIds.Contains(subscription.Id))
                    .CountAsync(timeoutToken);

                await Task.WhenAll(apiCountTask, builderCountTask);

                if (await apiCountTask == subscriptions.Count && await builderCountTask == subscriptions.Count)
                {
                    AnsiConsole.WriteLine("All subscriptions created.");
                    break;
                }
            }

            await Task.Delay(MonitorInterval, timeoutToken);
        }
    }

    private sealed record SubscriptionModel(int BeatportId, string Type);
}