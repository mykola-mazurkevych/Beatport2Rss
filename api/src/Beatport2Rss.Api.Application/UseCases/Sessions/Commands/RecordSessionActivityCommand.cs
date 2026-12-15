using Beatport2Rss.Api.Application.Interfaces.Persistence.Repositories;
using Beatport2Rss.Api.Domain.Sessions;

using Mediator;

namespace Beatport2Rss.Api.Application.UseCases.Sessions.Commands;

public sealed record RecordSessionActivityCommand(SessionId SessionId) : ICommand<bool>;

internal sealed class RecordSessionActivityCommandHandler(ISessionCommandRepository sessions)
    : ICommandHandler<RecordSessionActivityCommand, bool>
{
    public async ValueTask<bool> Handle(RecordSessionActivityCommand command, CancellationToken cancellationToken) =>
        await sessions.RecordActivityAsync(command.SessionId, cancellationToken);
}
