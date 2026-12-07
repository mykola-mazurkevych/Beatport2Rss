using Beatport2Rss.Api.Application.UseCases.Feeds.Commands;
using Beatport2Rss.Importer.Interfaces;

using Mediator;

namespace Beatport2Rss.Importer.Importers;

internal sealed class FeedImporter(IMediator mediator) :
    ImporterBase,
    IImporter
{
    public int ImportGroup => 1;

    public async Task ImportAsync(ImportContext context, CancellationToken cancellationToken = default)
    {
        var feedModels = await LoadLegacyDataAsync<FeedModel>(
            context.LegacyDatabaseConnectionString,
            commandText: "SELECT Name, IsActive FROM Feeds WHERE UserId = @userId",
            userId: context.SourceUserId,
            cancellationToken);

        foreach (var feedModel in feedModels)
        {
            var command = new CreateFeedCommand(context.DestinationUserId, feedModel.Name, AuthorName: null, feedModel.IsActive);
            var result = await mediator.Send(command, cancellationToken);
            ReportErrors(result);
        }
    }

    private sealed record FeedModel(string Name, bool IsActive);
}
