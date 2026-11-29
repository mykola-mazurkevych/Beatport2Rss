using Beatport2Rss.Api.Application.Interfaces.Persistence.Repositories;
using Beatport2Rss.Api.Domain.EmailConfirmations;
using Beatport2Rss.Common.Domain.Users;
using Beatport2Rss.Common.EntityFrameworkCore.Persistence.Interfaces;
using Beatport2Rss.Common.IntegrationEvents;
using Beatport2Rss.Common.IntegrationEvents.EmailConfirmations;
using Beatport2Rss.Common.Miscellaneous.Interfaces;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using EmailConfirmationOptions = Beatport2Rss.Api.Application.Options.EmailConfirmationOptions;

namespace Beatport2Rss.Api.Application.UseCases.EmailConfirmations.Commands;

public sealed record CreateEmailConfirmationCommand(Guid UserId);

public sealed class CreateEmailConfirmationCommandHandler(
    IUserCommandRepository userCommandRepository,
    IEmailConfirmationCommandRepository emailConfirmationCommandRepository,
    IIntegrationEventOutbox integrationEventOutbox,
    IUnitOfWork unitOfWork,
    IClock clock,
    IOptions<EmailConfirmationOptions> emailConfirmationOptions,
    ILogger<CreateEmailConfirmationCommandHandler> logger)
{
    private readonly EmailConfirmationOptions _emailConfirmationOptions = emailConfirmationOptions.Value;

    public async Task HandleAsync(CreateEmailConfirmationCommand command, CancellationToken cancellationToken = default)
    {
        if (!_emailConfirmationOptions.IsEnabled)
        {
            CreateEmailConfirmationCommandHandlerLoggerMessages.EmailConfirmationDisabled(logger);
            return;
        }

        var userId = UserId.Create(command.UserId);
        var user = await userCommandRepository.FindAsync(userId, cancellationToken);
        if (user is null)
        {
            CreateEmailConfirmationCommandHandlerLoggerMessages.UserNotFound(logger, command.UserId);
            return;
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
    }
}

internal static partial class CreateEmailConfirmationCommandHandlerLoggerMessages
{
    [LoggerMessage(Level = LogLevel.Information, Message = "Email confirmation disabled.")]
    public static partial void EmailConfirmationDisabled(ILogger logger);

    [LoggerMessage(Level = LogLevel.Information, Message = "User {UserId} not found.")]
    public static partial void UserNotFound(ILogger logger, Guid userId);
}