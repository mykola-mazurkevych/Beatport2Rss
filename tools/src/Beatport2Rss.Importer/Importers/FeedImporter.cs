using Beatport2Rss.Api.Application.UseCases.Feeds.Commands;
using Beatport2Rss.Common.Domain.Common;
using Beatport2Rss.Common.Domain.Feeds;
using Beatport2Rss.Common.Domain.Users;
using Beatport2Rss.Common.FluentResults.Extensions;
using Beatport2Rss.Importer.Interfaces;

using Light.GuardClauses.FrameworkExtensions;

using Microsoft.EntityFrameworkCore;

using Mediator;
using Spectre.Console;

using ApiFeed = Beatport2Rss.Api.Domain.Feeds.Feed;
using BuilderFeed = Beatport2Rss.Builder.Domain.Feeds.Feed;
using CollectorFeed = Beatport2Rss.Collector.Domain.Feeds.Feed;

namespace Beatport2Rss.Importer.Importers;

internal sealed class FeedImporter(
    IQueryable<ApiFeed> apiFeedsAsQueryable,
    IQueryable<BuilderFeed> builderFeedsAsQueryable,
    IQueryable<CollectorFeed> collectorFeedsAsQueryable,
    IMediator mediator) :
    ImporterBase,
    IImporter
{
    public int ImportGroup => 1;

    public async Task ImportAsync(ImportContext context, CancellationToken cancellationToken = default)
    {
        var feedModels = await LoadAsync(context, cancellationToken);
        var slugs = await CreateAsync(context.DestinationUserId, feedModels, cancellationToken);
        await MonitorAsync(slugs, cancellationToken);
    }

    private async Task<IReadOnlyCollection<FeedModel>> LoadAsync(
        ImportContext context,
        CancellationToken cancellationToken)
    {
        var feedModels = await LoadLegacyDataAsync<FeedModel>(
            context.LegacyDatabaseConnectionString,
            commandText: "SELECT Name, IsActive FROM Feeds WHERE UserId = @userId",
            userId: context.SourceUserId,
            cancellationToken);
        var feedModelsMap = feedModels.ToDictionary(feedModel => FeedName.Create(feedModel.Name));

        var existingFeedNames = await apiFeedsAsQueryable
            .Where(apiFeed => apiFeed.UserId == context.DestinationUserId)
            .Select(apiFeed => apiFeed.Name)
            .ToListAsync(cancellationToken);

        existingFeedNames.ForEach(feedName => feedModelsMap.Remove(feedName));

        return feedModelsMap.Values.AsReadOnlyList();
    }

    private async Task<IReadOnlyCollection<Slug>> CreateAsync(
        UserId userId,
        IReadOnlyCollection<FeedModel> feedModels,
        CancellationToken cancellationToken)
    {
        var slugs = new List<Slug>(feedModels.Count);
        foreach (var feedModel in feedModels)
        {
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
            var feedIds = await apiFeedsAsQueryable
                .Where(feed => slugs.Contains(feed.Slug))
                .Select(feed => feed.Id)
                .ToListAsync(timeoutToken);

            if (feedIds.Count == slugs.Count)
            {
                var builderFeedsCountTask = builderFeedsAsQueryable
                    .Where(feed => feedIds.Contains(feed.Id))
                    .CountAsync(timeoutToken);

                var collectorFeedsCountTask = collectorFeedsAsQueryable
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

    private sealed record FeedModel(string Name, bool IsActive);
}