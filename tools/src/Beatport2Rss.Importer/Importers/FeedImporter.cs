using Beatport2Rss.Api.Application.UseCases.Feeds.Commands;
using Beatport2Rss.Importer.Interfaces;

using Microsoft.Extensions.DependencyInjection;

namespace Beatport2Rss.Importer.Importers;

internal sealed class FeedImporter(IServiceScopeFactory scopeFactory) :
    ImporterBase(scopeFactory),
    IImporter
{
    public int ImportGroup => 1;

    public async Task ImportAsync(ImportContext context, CancellationToken cancellationToken = default)
    {
        var feedModels = await LoadLegacyDataAsync<FeedModel>(
            context.LegacyDatabaseConnectionString,
            commandText: 
            """
            SELECT
                F.Name,
                F.IsActive
            FROM Feeds AS F
            WHERE F.UserId = @userId
            """,
            userId: context.SourceUserId,
            cancellationToken);

        foreach (var feedModel in feedModels)
        {
            var command = new CreateFeedCommand(
                context.DestinationUserId,
                feedModel.Name,
                AuthorName: null,
                Description: null,
                feedModel.IsActive);
            var result = await SendAsync(command, cancellationToken);
            LogResult(result);
        }
    }

    private sealed record FeedModel(string Name, bool IsActive);
}