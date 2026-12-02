using Beatport2Rss.Api.Application.Interfaces.Persistence.Repositories;
using Beatport2Rss.Api.Domain.EmailConfirmations;
using Beatport2Rss.Common.Domain.Users;
using Beatport2Rss.Common.EntityFrameworkCore.Persistence.Interfaces;
using Beatport2Rss.Common.FluentResults.Extensions;
using Beatport2Rss.Common.IntegrationEvents;
using Beatport2Rss.Common.IntegrationEvents.EmailConfirmations;
using Beatport2Rss.Common.Miscellaneous.Interfaces;

using FluentResults;

using Mediator;

using Microsoft.Extensions.Options;

using EmailConfirmationOptions = Beatport2Rss.Api.Application.Options.EmailConfirmationOptions;

namespace Beatport2Rss.Api.Application.UseCases.EmailConfirmations.Commands;

public sealed record CreateEmailConfirmationCommand(UserId UserId) :
    ICommand<Result>;

internal sealed class CreateEmailConfirmationCommandHandler(
    IEmailConfirmationCommandRepository emailConfirmationCommandRepository,
    IUserCommandRepository userCommandRepository,
    IIntegrationEventOutbox integrationEventOutbox,
    IUnitOfWork unitOfWork,
    IClock clock,
    IOptions<EmailConfirmationOptions> emailConfirmationOptions) :
    ICommandHandler<CreateEmailConfirmationCommand, Result>
{
    private readonly EmailConfirmationOptions _emailConfirmationOptions = emailConfirmationOptions.Value;

    public async ValueTask<Result> Handle(
        CreateEmailConfirmationCommand command,
        CancellationToken cancellationToken = default)
    {
        if (!_emailConfirmationOptions.IsEnabled)
        {
            return Result.Unprocessable("Email confirmation delivery is disabled.");
        }

        var user = await userCommandRepository.FindAsync(command.UserId, cancellationToken);
        if (user is null)
        {
            return Result.NotFound("User not found.");
        }

        var emailConfirmationId = EmailConfirmationId.Create(Guid.NewGuid());
        var createdAt = clock.UtcNow;
        var expiresAt = createdAt + TimeSpan.FromHours(_emailConfirmationOptions.LifetimeInHours);
        var emailConfirmation = EmailConfirmation.Create(
            emailConfirmationId,
            createdAt,
            user.Id,
            user.EmailAddress,
            expiresAt);
        await emailConfirmationCommandRepository.AddAsync(emailConfirmation, cancellationToken);

        var emailConfirmationCreated = new EmailConfirmationCreated(
            Guid.CreateVersion7(),
            OccurredAt: clock.UtcNow,
            emailConfirmationId.Value);
        await integrationEventOutbox.EnqueueAsync(emailConfirmationCreated, cancellationToken);

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return Result.Ok();
    }
}
