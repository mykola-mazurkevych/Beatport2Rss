using Beatport2Rss.Api.Application.Interfaces.Persistence.Repositories;
using Beatport2Rss.Api.Domain.Sessions;
using Beatport2Rss.Common.EntityFrameworkCore.Persistence.Interfaces;
using Beatport2Rss.Common.FluentResults.Extensions;
using Beatport2Rss.Common.Miscellaneous.Interfaces;

using FluentResults;

using Mediator;

namespace Beatport2Rss.Api.Application.UseCases.Sessions.Commands;

public sealed record RecordSessionActivityCommand(SessionId SessionId) : ICommand<Result>;

internal sealed class RecordSessionActivityCommandHandler(
    ISessionCommandRepository sessions,
    IDatabaseTransaction transaction,
    IUnitOfWork unitOfWork,
    IClock clock) : ICommandHandler<RecordSessionActivityCommand, Result>
{
    public async ValueTask<Result> Handle(RecordSessionActivityCommand command, CancellationToken cancellationToken) =>
        await transaction.ExecuteAsync(
            async () =>
            {
                var session = await sessions.FindForUpdateAsync(command.SessionId, cancellationToken);
                if (session is null || !session.TryRecordActivity(clock.UtcNow))
                {
                    return Result.Unauthorized("The session is invalid or has expired.");
                }

                await unitOfWork.SaveChangesAsync(cancellationToken);
                return Result.Ok();
            },
            cancellationToken);
}
