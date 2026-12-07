using Beatport2Rss.Api.Application.UseCases.Subscriptions.Commands;
using Beatport2Rss.Common.Domain.Beatport;
using Beatport2Rss.Common.Domain.Subscriptions;
using Beatport2Rss.Common.Domain.Tags;
using Beatport2Rss.Common.FluentResults.Extensions;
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

    private async Task CreateAsync(
        ImportContext context,
        IReadOnlyCollection<SubscriptionTagModel> subscriptionTagModels,
        CancellationToken cancellationToken)
    {
        var tagsByName = await apiTagsAsQueryable
            .Where(tag => tag.UserId == context.DestinationUserId)
            .Select(tag => new { tag.Name, tag.Id, tag.Slug })
            .ToDictionaryAsync(tag => tag.Name, cancellationToken);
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
        var destinationSubscriptionIds = subscriptions.Values
            .Select(subscription => subscription.Id)
            .ToList();
        var existingSubscriptionTags = await apiSubscriptionsAsQueryable
            .Where(subscription => destinationSubscriptionIds.Contains(subscription.Id))
            .SelectMany(subscription => subscription.Tags.Select(subscriptionTag => new
            {
                subscriptionTag.SubscriptionId,
                subscriptionTag.TagId,
            }))
            .ToListAsync(cancellationToken);
        var existingSubscriptionTagKeys = existingSubscriptionTags
            .Select(subscriptionTag => (subscriptionTag.SubscriptionId, subscriptionTag.TagId))
            .ToHashSet();

        foreach (var subscriptionTagModel in subscriptionTagModels)
        {
            var tagName = TagName.Create(subscriptionTagModel.TagName);
            var tag = tagsByName[tagName];

            var subscriptionType = Enum.Parse<SubscriptionType>(subscriptionTagModel.Type);
            var beatportId = BeatportId.Create(subscriptionTagModel.BeatportId);
            var subscription = subscriptions[(subscriptionType, beatportId)];

            if (!existingSubscriptionTagKeys.Add((subscription.Id, tag.Id)))
            {
                continue;
            }

            var command = new CreateSubscriptionTagCommand(
                context.DestinationUserId,
                subscription.Slug,
                tag.Slug);
            var result = await mediator.Send(command, cancellationToken);
            if (result.IsFailed)
            {
                AnsiConsole.WriteLine(result.Error.Message);
            }
        }
    }

    private sealed record SubscriptionTagModel(string TagName, int BeatportId, string Type);
}