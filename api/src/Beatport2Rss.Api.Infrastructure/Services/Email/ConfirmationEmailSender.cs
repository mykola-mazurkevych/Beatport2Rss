using Beatport2Rss.Api.Application.Interfaces.Services.Email;
using Beatport2Rss.Common.Email.Interfaces;
using Beatport2Rss.Common.Email.Models;

namespace Beatport2Rss.Api.Infrastructure.Services.Email;

internal sealed class ConfirmationEmailSender(
    IEmailClient emailClient,
    IEmailTemplateLoader emailTemplateLoader,
    IEmailTemplateRenderer emailTemplateRenderer) :
    IConfirmationEmailSender
{
    public async Task SendAsync(
        ConfirmationEmailData emailData,
        string? idempotencyKey = null,
        CancellationToken cancellationToken = default)
    {
        var emailTemplate = await emailTemplateLoader.LoadAsync<ConfirmationEmailSender>(cancellationToken);
        var emailContent = emailTemplateRenderer.Render(emailTemplate, emailData);

        var emailMessage = new EmailMessage(
            emailData.Sender,
            new EmailRecipient(emailData.RecipientAddress, emailData.RecipientName),
            emailContent);

        await emailClient.SendAsync(emailMessage, idempotencyKey, cancellationToken);
    }
}