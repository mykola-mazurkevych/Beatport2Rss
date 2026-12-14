using Beatport2Rss.Builder.Application.UseCases.Feeds.Commands;

using Quartz;

using Wolverine;

namespace Beatport2Rss.Builder.Jobs.Jobs;

internal sealed class BuildRssFeedDocumentsJob(IMessageBus messageBus) :
    IJob
{
    public async ValueTask Execute(IJobExecutionContext context, CancellationToken cancellationToken)
    {
        var command = new BuildRssFeedDocumentsCommand();
        await messageBus.InvokeAsync(command, cancellationToken);
    }
}
