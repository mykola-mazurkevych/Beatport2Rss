using Beatport2Rss.Common.Domain.Users;
using Beatport2Rss.Common.FluentResults.Extensions;

using FluentResults;

using Mediator;

namespace Beatport2Rss.Api.Application.UseCases.Users.Commands;

public sealed record UpdateUserStatusCommand(
    UserId UserId,
    bool IsActive) :
    ICommand<Result>;

internal sealed class UpdateUserStatusCommandHandler :
    ICommandHandler<UpdateUserStatusCommand, Result>
{
    public ValueTask<Result> Handle(
        UpdateUserStatusCommand command,
        CancellationToken cancellationToken) =>
        ValueTask.FromResult(Result.Conflict("Status updates are disabled until email confirmation can be verified."));
}