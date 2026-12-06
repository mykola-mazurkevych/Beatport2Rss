using Beatport2Rss.Api.Application.UseCases.Feeds.Commands;
using Beatport2Rss.Common.Domain.Common;
using Beatport2Rss.Common.Domain.Users;
using Beatport2Rss.Common.FluentResults.Extensions;
using Beatport2Rss.Importer.Attributes;
using Beatport2Rss.Importer.Interfaces;

using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

using Mediator;
using Spectre.Console;

using ApiFeed = Beatport2Rss.Api.Domain.Feeds.Feed;
using BuilderFeed = Beatport2Rss.Builder.Domain.Feeds.Feed;
using CollectorFeed = Beatport2Rss.Collector.Domain.Feeds.Feed;

namespace Beatport2Rss.Importer.Importers;

internal sealed class FeedImporter(
    IQueryable<ApiFeed> apiFeeds,
    IQueryable<BuilderFeed> builderFeeds,
    IQueryable<CollectorFeed> collectorFeeds,
    IMediator mediator) :
    ImporterBase,
    IImporter
{
    public int ImportGroup => 1;

    public async Task ImportAsync(ImportContext context, CancellationToken cancellationToken = default)
    {
        var userId = UserId.Create(context.DestinationUserId);

        var (feedModels, nameToFeedMap) = await LoadAsync(context, userId, cancellationToken);
        var slugs = await CreateAsync(userId, feedModels, nameToFeedMap, cancellationToken);
        await MonitorAsync(slugs, cancellationToken);
    }

    private async Task<(IReadOnlyCollection<FeedModel>, IReadOnlyDictionary<string, ApiFeed>)> LoadAsync(
        ImportContext context,
        UserId userId,
        CancellationToken cancellationToken)
    {
        var getFeedModelsTask = LoadLegacyDataAsync<FeedModel>(
            context.LegacyDatabaseConnectionString,
            parameters: [new SqlParameter("@userId", context.SourceUserId) { SourceColumn = "UserId" }],
            cancellationToken);
        var getExistingFeedsTask = apiFeeds
            .Where(feed => feed.UserId == userId)
            .ToListAsync(cancellationToken);

        await Task.WhenAll(getFeedModelsTask, getExistingFeedsTask);

        var feedModels = (await getFeedModelsTask).ToList().AsReadOnly();
        var feeds = await getExistingFeedsTask;
        var nameToFeedMap = feeds.ToDictionary(feed => feed.Name.Value, StringComparer.OrdinalIgnoreCase).AsReadOnly();

        return (feedModels, nameToFeedMap);
    }

    private async Task<IReadOnlyCollection<Slug>> CreateAsync(
        UserId userId,
        IReadOnlyCollection<FeedModel> feedModels,
        IReadOnlyDictionary<string, ApiFeed> nameToFeedMap,
        CancellationToken cancellationToken)
    {
        var slugs = new List<Slug>(feedModels.Count);
        foreach (var feedModel in feedModels)
        {
            if (nameToFeedMap.ContainsKey(feedModel.Name))
            {
                AnsiConsole.WriteLine($"Feed '{feedModel.Name}' already exists");
                continue;
            }

            var command = new CreateFeedCommand(userId, feedModel.Name, AuthorName: null, feedModel.IsActive);
            var result = await mediator.Send(command, cancellationToken);
            if (result.IsFailed)
            {
                AnsiConsole.WriteLine(result.Error.Message);
                continue;
            }

            slugs.Add(result.Value);
        }

        return slugs;
    }

    private async Task MonitorAsync(
        IReadOnlyCollection<Slug> slugs,
        CancellationToken cancellationToken)
    {
        if (slugs.Count == 0)
        {
            return;
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(MonitorTimeout);
        var timeoutToken = timeout.Token;

        while (true)
        {
            var feedIds = await apiFeeds
                .Where(feed => slugs.Contains(feed.Slug))
                .Select(feed => feed.Id)
                .ToListAsync(timeoutToken);

            if (feedIds.Count == slugs.Count)
            {
                var builderFeedsCountTask = builderFeeds
                    .Where(feed => feedIds.Contains(feed.Id))
                    .CountAsync(timeoutToken);

                var collectorFeedsCountTask = collectorFeeds
                    .Where(feed => feedIds.Contains(feed.Id))
                    .CountAsync(timeoutToken);

                await Task.WhenAll(builderFeedsCountTask, collectorFeedsCountTask);

                var builderFeedsCount = await builderFeedsCountTask;
                var collectorFeedsCount = await collectorFeedsCountTask;

                if (builderFeedsCount == slugs.Count && collectorFeedsCount == slugs.Count)
                {
                    AnsiConsole.WriteLine("All feeds created.");
                    break;
                }

            }

            await Task.Delay(MonitorInterval, timeout.Token);
        }
    }

    [TableName("Feeds")]
    private sealed record FeedModel(
        string Name,
        bool IsActive);
}