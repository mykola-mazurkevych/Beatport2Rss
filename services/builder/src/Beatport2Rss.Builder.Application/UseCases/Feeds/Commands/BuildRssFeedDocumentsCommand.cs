using Beatport2Rss.Builder.Application.Interfaces.Persistence.Repositories;

namespace Beatport2Rss.Builder.Application.UseCases.Feeds.Commands;

public sealed record BuildRssFeedDocumentsCommand;

public sealed class BuildRssFeedDocumentsCommandHandler(
    IFeedCommandRepository feedCommandRepository)
{
    public async Task<IEnumerable<object>> HandleAsync(
        BuildRssFeedDocumentsCommand command,
        CancellationToken cancellationToken = default)
    {
        var feedIds = await feedCommandRepository.FindAllFeedIdsAsync(cancellationToken);
        return feedIds.Select(feedId => new BuildRssFeedDocumentCommand(feedId.Value));
    }
}
