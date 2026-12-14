using Beatport2Rss.Api.Application.UseCases.EmailConfirmations.Commands;
using Beatport2Rss.Common.Domain.Users;
using Beatport2Rss.Common.FluentResults.Extensions;
using Beatport2Rss.Common.IntegrationEvents.Users;

using Mediator;

namespace Beatport2Rss.Api.Application.UseCases.Users.IntegrationEvents;

public static class UserCreatedHandler
{
    public static async Task Handle(
        UserCreated userCreated,
        IMediator mediator,
        CancellationToken cancellationToken)
    {
        var userId = UserId.Create(userCreated.UserId);
        var command = new CreateEmailConfirmationCommand(userId);
        var result = await mediator.Send(command, cancellationToken);

        if (result is { IsFailed: true, IsUnprocessable: false })
        {
            throw new InvalidOperationException(result.Error.Message);
        }
    }
}
