using Beatport2Rss.Api.Application.UseCases.Subscriptions.Commands;
using Beatport2Rss.Common.Domain.Beatport;
using Beatport2Rss.Common.Domain.Subscriptions;
using Beatport2Rss.Common.Domain.Tags;
using Beatport2Rss.Importer.Interfaces;

using Light.GuardClauses.FrameworkExtensions;

using Microsoft.EntityFrameworkCore;

using Mediator;
using Spectre.Console;

using ApiSubscription = Beatport2Rss.Api.Domain.Subscriptions.Subscription;
using ApiTag = Beatport2Rss.Api.Domain.Tags.Tag;

namespace Beatport2Rss.Importer.Importers;

internal sealed class SubscriptionTagImporter(
    IQueryable<ApiSubscription> apiSubscriptionsAsQueryable,
    IQueryable<ApiTag> apiTagsAsQueryable,
    IMediator mediator) :
    ImporterBase,
    IImporter
{
    public int ImportGroup => 2;

    public async Task ImportAsync(ImportContext context, CancellationToken cancellationToken = default)
    {
        var subscriptionTagModels = await LoadAsync(context, cancellationToken);
        await CreateAsync(context, subscriptionTagModels, cancellationToken);
    }

    private static async Task<IReadOnlyCollection<SubscriptionTagModel>> LoadAsync(
        ImportContext context,
        CancellationToken cancellationToken)
    {
        var subscriptionTagModels = await LoadLegacyDataAsync<SubscriptionTagModel>(
            context.LegacyDatabaseConnectionString,
            commandText:
            """
            SELECT DISTINCT T.Name AS TagName, S.BeatportId, S.Type
            FROM TagSubscriptions AS TS
                INNER JOIN Tags AS T
                    ON T.Id = TS.TagId
                INNER JOIN Subscriptions AS S
                    ON S.Id = TS.SubscriptionId
            WHERE T.UserId = @userId
            """,
            userId: context.SourceUserId,
            cancellationToken);

        return subscriptionTagModels.AsReadOnlyList();
    }

    internal async Task CreateAsync(
        ImportContext context,
        IReadOnlyCollection<SubscriptionTagModel> subscriptionTagModels,
        CancellationToken cancellationToken)
    {
        var tagsByName = await apiTagsAsQueryable
            .Where(tag => tag.UserId == context.DestinationUserId)
            .Select(tag => new { tag.Name, tag.Slug })
            .ToDictionaryAsync(tag => tag.Name, tag => tag.Slug, cancellationToken);
        var subscriptions = await apiSubscriptionsAsQueryable
            .Select(subscription => new
            {
                subscription.Type,
                subscription.BeatportId,
                subscription.Slug,
            })
            .ToDictionaryAsync(
                subscription => (subscription.Type, subscription.BeatportId),
                subscription => subscription.Slug,
                cancellationToken);

        foreach (var subscriptionTagModel in subscriptionTagModels)
        {
            var tagName = TagName.Create(subscriptionTagModel.TagName);
            var subscriptionType = Enum.Parse<SubscriptionType>(subscriptionTagModel.Type);
            var beatportId = BeatportId.Create(subscriptionTagModel.BeatportId);
            if (!tagsByName.TryGetValue(tagName, out var tagSlug) ||
                !subscriptions.TryGetValue((subscriptionType, beatportId), out var subscriptionSlug))
            {
                AnsiConsole.WriteLine(
                    $"Subscription tag skipped: tag '{subscriptionTagModel.TagName}' or subscription '{subscriptionType} {beatportId}' is not available in API. Run the import again.");
                continue;
            }

            var command = new CreateSubscriptionTagCommand(
                context.DestinationUserId,
                subscriptionSlug,
                tagSlug);
            var result = await mediator.Send(command, cancellationToken);
            ReportErrors(result);
        }
    }

    internal sealed record SubscriptionTagModel(string TagName, int BeatportId, string Type);
}