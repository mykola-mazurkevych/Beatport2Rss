using Beatport2Rss.Api.Application.Extensions;
using Beatport2Rss.Api.Application.Interfaces.Persistence.Repositories;
using Beatport2Rss.Api.Domain.EmailConfirmations;
using Beatport2Rss.Common.Email.Interfaces;
using Beatport2Rss.Common.Miscellaneous.Interfaces;

using Microsoft.Extensions.Options;

using EmailConfirmationOptions = Beatport2Rss.Api.Application.Options.EmailConfirmationOptions;

namespace Beatport2Rss.Api.Application.UseCases.EmailConfirmations.Commands;

public sealed record SendEmailConfirmationCommand(Guid EmailConfirmationId);

public sealed class SendEmailConfirmationCommandHandler(
    IEmailConfirmationQueryRepository emailConfirmationQueryRepository,
    IEmailClient emailClient,
    IClock clock,
    IOptions<EmailConfirmationOptions> emailConfirmationOptions)
{
    private readonly EmailConfirmationOptions _emailConfirmationOptions = emailConfirmationOptions.Value;

    public async Task HandleAsync(
        SendEmailConfirmationCommand command,
        CancellationToken cancellationToken = default)
    {
        if (!_emailConfirmationOptions.IsEnabled)
        {
            return;
        }

        var emailConfirmationId = EmailConfirmationId.Create(command.EmailConfirmationId);
        var emailConfirmation = await emailConfirmationQueryRepository.FindAsync(emailConfirmationId, cancellationToken);
        if (emailConfirmation is null || emailConfirmation.IsExpired(clock) || emailConfirmation.IsConfirmed)
        {
            return;
        }

        List<string?> names = [emailConfirmation.FirstName?.Trim(), emailConfirmation.LastName?.Trim()];
        var displayName = string.Join(", ", names.Where(name => !string.IsNullOrEmpty(name)));
        await emailClient.SendAsync(
            _emailConfirmationOptions.TemplateName,
            recipient: (emailConfirmation.EmailAddress.Value, displayName),
            variables: new Dictionary<string, object>
            {
                { "hours", _emailConfirmationOptions.LifetimeInHours },
                { "expiresAt", emailConfirmation.ExpiresAt },
                { "confirmationLink", "" },
            },
            idempotencyKey: emailConfirmationId.ToString(),
            cancellationToken);
    }
}