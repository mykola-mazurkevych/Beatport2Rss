using Beatport2Rss.Collector.Application.UseCases.Subscriptions.Commands;
using Beatport2Rss.Common.Domain.Beatport;
using Beatport2Rss.Common.Domain.Subscriptions;
using Beatport2Rss.Importer.Interfaces;

using Light.GuardClauses.FrameworkExtensions;

using Microsoft.EntityFrameworkCore;

using Spectre.Console;

using Wolverine;

using ApiSubscription = Beatport2Rss.Api.Domain.Subscriptions.Subscription;
using BuilderSubscription = Beatport2Rss.Builder.Domain.Subscriptions.Subscription;
using CollectorSubscription = Beatport2Rss.Collector.Domain.Subscriptions.Subscription;

namespace Beatport2Rss.Importer.Importers;

internal sealed class SubscriptionImporter(
    IQueryable<ApiSubscription> apiSubscriptionsAsQueryable,
    IQueryable<BuilderSubscription> builderSubscriptionsAsQueryable,
    IQueryable<CollectorSubscription> collectorSubscriptionsAsQueryable,
    IMessageBus messageBus) :
    ImporterBase,
    IImporter
{
    public int ImportGroup => 1;

    public async Task ImportAsync(ImportContext context, CancellationToken cancellationToken = default)
    {
        var subscriptionModels = await LoadAsync(context, cancellationToken);
        var subscriptions = await CreateAsync(subscriptionModels, cancellationToken);
        await MonitorAsync(subscriptions, cancellationToken);
    }

    private async Task<IReadOnlyCollection<SubscriptionModel>> LoadAsync(
        ImportContext context,
        CancellationToken cancellationToken)
    {
        var subscriptionModels = await LoadLegacyDataAsync<SubscriptionModel>(
            context.LegacyDatabaseConnectionString,
            commandText: """
                SELECT BeatportId, Type
                FROM Subscriptions AS S
                WHERE EXISTS (
                    SELECT 1
                    FROM FeedSubscriptions AS FS
                        INNER JOIN Feeds AS F
                            ON F.Id = FS.FeedId
                    WHERE FS.SubscriptionId = S.Id
                        AND F.UserId = @userId
                )
                OR EXISTS (
                    SELECT 1
                    FROM TagSubscriptions AS TS
                        INNER JOIN Tags AS T
                            ON T.Id = TS.TagId
                    WHERE TS.SubscriptionId = S.Id
                        AND T.UserId = @userId
                )
                """,
            userId: context.SourceUserId,
            cancellationToken);
        var subscriptionModelsMap = subscriptionModels
            .ToDictionary(subscriptionModel =>
            {
                var type = Enum.Parse<SubscriptionType>(subscriptionModel.Type);
                var beatportId = BeatportId.Create(subscriptionModel.BeatportId);
                return (type, beatportId);
            });

        var existingSubscriptions = await collectorSubscriptionsAsQueryable
            .Select(subscription => new { subscription.Type, subscription.BeatportId })
            .ToListAsync(cancellationToken);

        existingSubscriptions.ForEach(subscription => subscriptionModelsMap.Remove((subscription.Type, subscription.BeatportId)));

        return subscriptionModelsMap.Values.AsReadOnlyList();
    }

    private async Task<IReadOnlyCollection<(SubscriptionType, BeatportId)>> CreateAsync(
        IReadOnlyCollection<SubscriptionModel> subscriptionModels,
        CancellationToken cancellationToken)
    {
        var subscriptions = new HashSet<(SubscriptionType, BeatportId)>();
        foreach (var subscriptionModel in subscriptionModels)
        {
            var type = Enum.Parse<SubscriptionType>(subscriptionModel.Type);
            var beatportId = BeatportId.Create(subscriptionModel.BeatportId);

            var command = new CreateSubscriptionCommand(type, subscriptionModel.BeatportId);
            await messageBus.InvokeAsync(command, cancellationToken);
            subscriptions.Add((type, beatportId));
        }

        return subscriptions;
    }

    private async Task MonitorAsync(
        IReadOnlyCollection<(SubscriptionType, BeatportId)> subscriptions,
        CancellationToken cancellationToken)
    {
        if (subscriptions.Count == 0)
        {
            return;
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(MonitorTimeout);
        var timeoutToken = timeout.Token;
        var beatportIds = subscriptions.Select(subscription => subscription.Item2).ToList();

        while (true)
        {
            var subscriptionsMap = await collectorSubscriptionsAsQueryable
                .Where(subscription => beatportIds.Contains(subscription.BeatportId))
                .Select(subscription => new { subscription.Id, subscription.Type, subscription.BeatportId })
                .ToDictionaryAsync(
                    subscription => (subscription.Type, subscription.BeatportId),
                    subscription => subscription.Id,
                    timeoutToken);
            var subscriptionIds = subscriptionsMap
                .Where(subscription => subscriptions.Contains(subscription.Key))
                .Select(subscription => subscription.Value)
                .ToList();

            if (subscriptionIds.Count == subscriptions.Count)
            {
                var apiSubscriptionsCountTask = apiSubscriptionsAsQueryable
                    .Where(subscription => subscriptionIds.Contains(subscription.Id))
                    .CountAsync(timeoutToken);
                var builderSubscriptionsCountTask = builderSubscriptionsAsQueryable
                    .Where(subscription => subscriptionIds.Contains(subscription.Id))
                    .CountAsync(timeoutToken);

                await Task.WhenAll(apiSubscriptionsCountTask, builderSubscriptionsCountTask);

                var apiSubscriptionsCount = await apiSubscriptionsCountTask;
                var builderSubscriptionsCount = await builderSubscriptionsCountTask;

                if (apiSubscriptionsCount == subscriptions.Count && builderSubscriptionsCount == subscriptions.Count)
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