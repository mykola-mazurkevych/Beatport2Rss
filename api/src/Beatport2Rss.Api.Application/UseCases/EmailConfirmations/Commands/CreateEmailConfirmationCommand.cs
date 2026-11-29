using Beatport2Rss.Api.Application.Interfaces.Persistence.Repositories;
using Beatport2Rss.Api.Application.Options;
using Beatport2Rss.Api.Domain.EmailConfirmations;
using Beatport2Rss.Common.Domain.Users;
using Beatport2Rss.Common.EntityFrameworkCore.Persistence.Interfaces;
using Beatport2Rss.Common.IntegrationEvents;
using Beatport2Rss.Common.IntegrationEvents.EmailConfirmations;
using Beatport2Rss.Common.Miscellaneous.Interfaces;

using Microsoft.Extensions.Options;

namespace Beatport2Rss.Api.Application.UseCases.EmailConfirmations.Commands;

public sealed record CreateEmailConfirmationCommand(Guid UserId);

public sealed class CreateEmailConfirmationCommandHandler(
    IEmailConfirmationCommandRepository emailConfirmationCommandRepository,
    IUserCommandRepository userCommandRepository,
    IIntegrationEventOutbox integrationEventOutbox,
    IUnitOfWork unitOfWork,
    IClock clock,
    IOptions<EmailConfirmationOptions> emailConfirmationOptions)
{
    private readonly EmailConfirmationOptions _emailConfirmationOptions = emailConfirmationOptions.Value;

    public async Task HandleAsync(
        CreateEmailConfirmationCommand command,
        CancellationToken cancellationToken = default)
    {
        if (!_emailConfirmationOptions.IsEnabled)
        {
            return;
        }

        var userId = UserId.Create(command.UserId);
        var user = await userCommandRepository.LoadAsync(userId, cancellationToken);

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
    }
}