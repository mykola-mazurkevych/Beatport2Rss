using Beatport2Rss.Api.Application.Extensions;
using Beatport2Rss.Api.Application.Interfaces.Persistence.Repositories;
using Beatport2Rss.Api.Domain.EmailConfirmations;
using Beatport2Rss.Common.EntityFrameworkCore.Persistence.Interfaces;
using Beatport2Rss.Common.FluentResults.Extensions;
using Beatport2Rss.Common.IntegrationEvents;
using Beatport2Rss.Common.IntegrationEvents.EmailConfirmations;
using Beatport2Rss.Common.Miscellaneous.Interfaces;

using FluentResults;

using Mediator;

namespace Beatport2Rss.Api.Application.UseCases.EmailConfirmations.Commands;

public sealed record ConfirmEmailConfirmationCommand(
    EmailConfirmationId Id,
    bool IsConfirmed) :
    ICommand<Result>;

internal sealed class ConfirmEmailConfirmationCommandHandler(
    IEmailConfirmationCommandRepository emailConfirmationCommandRepository,
    IUserCommandRepository userCommandRepository,
    IIntegrationEventOutbox outbox,
    IUnitOfWork unitOfWork,
    IClock clock) :
    ICommandHandler<ConfirmEmailConfirmationCommand, Result>
{
    public async ValueTask<Result> Handle(ConfirmEmailConfirmationCommand command, CancellationToken cancellationToken)
    {
        if (!command.IsConfirmed)
        {
            return Result.Unprocessable("Email confirmation was not confirmed");
        }

        var emailConfirmation = await emailConfirmationCommandRepository.FindAsync(command.Id, cancellationToken);
        return emailConfirmation switch
        {
            null => Result.NotFound("Email confirmation not found"),
            { IsConfirmed: true } => Result.Conflict("Email confirmation already confirmed"),
            not null when emailConfirmation.IsExpired(clock) => Result.Unprocessable("Email confirmation is expired"),
            not null when !await userCommandRepository.ExistsAsync(emailConfirmation.UserId, emailConfirmation.EmailAddress, cancellationToken) => Result.Unprocessable("Email address does not match"),
            _ => await ConfirmAsync(emailConfirmation, cancellationToken),
        };
    }

    private async Task<Result> ConfirmAsync(EmailConfirmation emailConfirmation, CancellationToken cancellationToken)
    {
        emailConfirmation.Confirm(clock.UtcNow);
        emailConfirmationCommandRepository.Update(emailConfirmation);

        var emailConfirmed = new EmailConfirmed(
            Id: Guid.CreateVersion7(),
            OccurredAt: clock.UtcNow,
            emailConfirmation.UserId.Value,
            emailConfirmation.EmailAddress.Value);
        await outbox.EnqueueAsync(emailConfirmed, cancellationToken);

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return Result.Ok();
    }
}
