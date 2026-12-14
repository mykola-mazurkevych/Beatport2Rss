using Beatport2Rss.Api.Application.UseCases.Subscriptions.Commands;
using Beatport2Rss.Api.Domain.Subscriptions;
using Beatport2Rss.Api.Domain.Tags;
using Beatport2Rss.Common.Domain.Beatport;
using Beatport2Rss.Common.Domain.Subscriptions;
using Beatport2Rss.Common.Domain.Tags;
using Beatport2Rss.Importer.Interfaces;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Beatport2Rss.Importer.Importers;

internal sealed class SubscriptionTagImporter(
    IQueryable<Subscription> subscriptionsAsQueryable,
    IQueryable<Tag> tagsAsQueryable,
    IServiceScopeFactory scopeFactory) :
    ImporterBase(scopeFactory),
    IImporter
{
    public int ImportGroup => 2;

    public async Task ImportAsync(ImportContext context, CancellationToken cancellationToken = default)
    {
        var subscriptionTagModels = await LoadLegacyDataAsync<SubscriptionTagModel>(
            context.LegacyDatabaseConnectionString,
            commandText:
            """
            SELECT
                S.Type AS SubscriptionType,
                CAST(S.BeatportId as int) AS BeatportId,
                T.Name AS TagName
            FROM TagSubscriptions AS TS
                INNER JOIN Tags AS T
                    ON T.Id = TS.TagId
                INNER JOIN Subscriptions AS S
                    ON S.Id = TS.SubscriptionId
            WHERE T.UserId = @userId
            """,
            userId: context.SourceUserId,
            cancellationToken);

        var beatportIds = subscriptionTagModels
            .Select(subscriptionTagModel => BeatportId.Create(subscriptionTagModel.BeatportId))
            .ToList();
        var subscriptions = await subscriptionsAsQueryable
            .Where(subscription => beatportIds.Contains(subscription.BeatportId))
            .ToDictionaryAsync(
                subscription => (subscription.Type, subscription.BeatportId),
                cancellationToken);

        var tagNames = subscriptionTagModels
            .Select(subscriptionTagModel => TagName.Create(subscriptionTagModel.TagName))
            .ToList();
        var tags = await tagsAsQueryable
            .Where(tag =>
                tag.UserId == context.DestinationUserId &&
                tagNames.Contains(tag.Name))
            .ToDictionaryAsync(
                tag => tag.Name,
                cancellationToken);

        foreach (var subscriptionTagModel in subscriptionTagModels)
        {
            var subscriptionType = Enum.Parse<SubscriptionType>(subscriptionTagModel.SubscriptionType);
            var beatportId = BeatportId.Create(subscriptionTagModel.BeatportId);
            var subscription = subscriptions[(subscriptionType, beatportId)];

            var tagName = TagName.Create(subscriptionTagModel.TagName);
            var tag = tags[tagName];

            var command = new CreateSubscriptionTagCommand(
                context.DestinationUserId,
                subscription.Slug,
                tag.Slug);
            var result = await SendAsync(command, cancellationToken);
            LogResult(result);
        }
    }

    private sealed record SubscriptionTagModel(string SubscriptionType, int BeatportId, string TagName);
}
