using Beatport2Rss.Api.Application.Extensions;
using Beatport2Rss.Api.Application.Interfaces.Persistence.Repositories;
using Beatport2Rss.Api.Domain.EmailConfirmations;
using Beatport2Rss.Common.Email.Interfaces;
using Beatport2Rss.Common.Email.Models;
using Beatport2Rss.Common.Miscellaneous.Interfaces;

using Microsoft.Extensions.Options;

using EmailConfirmationOptions = Beatport2Rss.Api.Application.Options.EmailConfirmationOptions;

namespace Beatport2Rss.Api.Application.UseCases.EmailConfirmations.Commands;

public sealed record SendEmailConfirmationCommand(Guid EmailConfirmationId);

public sealed class SendEmailConfirmationCommandHandler(
    IEmailConfirmationQueryRepository emailConfirmationQueryRepository,
    IEmailSender emailSender,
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

        var emailData = new ConfirmationEmailData(
            Sender: _emailConfirmationOptions.From,
            Recipient: (emailConfirmation.EmailAddress.Value, emailConfirmation.RecipientName),
            ConfirmationLink: $"{_emailConfirmationOptions.Uri.AbsoluteUri.TrimEnd('/')}/{emailConfirmationId}",
            emailConfirmation.ExpiresAt,
            _emailConfirmationOptions.LifetimeInHours);

        await emailSender.SendAsync(emailData, idempotencyKey: emailConfirmationId.ToString(), cancellationToken);
    }

    // ReSharper disable NotAccessedPositionalProperty.Local
    private sealed record ConfirmationEmailData(
        string Sender,
        (string EmailAddress, string? DisplayName) Recipient,
        string ConfirmationLink,
        DateTimeOffset ExpiresAt,
        int LifetimeInHours) :
        EmailData(Sender, Recipient);
}