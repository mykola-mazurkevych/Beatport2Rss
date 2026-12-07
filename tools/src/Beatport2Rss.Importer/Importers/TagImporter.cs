using Beatport2Rss.Api.Application.UseCases.Tags.Commands;
using Beatport2Rss.Importer.Interfaces;

using Mediator;

namespace Beatport2Rss.Importer.Importers;

internal sealed class TagImporter(IMediator mediator) :
    ImporterBase,
    IImporter
{
    public int ImportGroup => 1;

    public async Task ImportAsync(ImportContext context, CancellationToken cancellationToken = default)
    {
        var tagModels = await LoadLegacyDataAsync<TagModel>(
            context.LegacyDatabaseConnectionString,
            commandText: "SELECT Name FROM Tags WHERE UserId = @userId",
            userId: context.SourceUserId,
            cancellationToken);

        foreach (var tagModel in tagModels)
        {
            var command = new CreateTagCommand(context.DestinationUserId, tagModel.Name);
            var result = await mediator.Send(command, cancellationToken);
            ReportErrors(result);
        }
    }

    private sealed record TagModel(string Name);
}
