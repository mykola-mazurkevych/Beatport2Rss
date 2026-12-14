using Beatport2Rss.Api.Application.UseCases.Users.Commands;
using Beatport2Rss.Common.Domain.Users;
using Beatport2Rss.Common.IntegrationEvents.EmailConfirmations;

using Mediator;

namespace Beatport2Rss.Api.Application.UseCases.EmailConfirmations.IntegrationEvents;

public static class EmailConfirmedHandler
{
    public static async Task Handle(
        EmailConfirmed message,
        IMediator mediator,
        CancellationToken cancellationToken)
    {
        var command = new UpdateUserStatusCommand(
            UserId.Create(message.UserId),
            IsActive: true,
            message.EmailAddress);
        await mediator.Send(command, cancellationToken); // TODO: handle result somehow in the future?
    }
}
