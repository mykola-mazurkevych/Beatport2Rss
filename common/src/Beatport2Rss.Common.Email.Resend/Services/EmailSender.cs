using Beatport2Rss.Common.Email.Interfaces;
using Beatport2Rss.Common.Email.Models;
using Beatport2Rss.Common.Email.Resend.Interfaces;
using Beatport2Rss.Common.Email.Resend.Models;

namespace Beatport2Rss.Common.Email.Resend.Services;

internal sealed class EmailSender(
    IEmailClient emailClient,
    IEmailTemplateLoader emailTemplateLoader,
    IEmailTemplateRenderer emailTemplateRenderer) :
    IEmailSender
{
    public async Task SendAsync<TEmailData>(
        TEmailData emailData,
        string? idempotencyKey = null,
        CancellationToken cancellationToken = default)
        where TEmailData : EmailData
    {
        var recipient = new EmailRecipient(emailData.Recipient.EmailAddress, emailData.Recipient.DisplayName);
        var template = await emailTemplateLoader.LoadAsync<TEmailData>(cancellationToken);
        var content = emailTemplateRenderer.Render(template, emailData);
        var message = new EmailMessage(emailData.Sender, recipient, content);

        await emailClient.SendAsync(message, idempotencyKey, cancellationToken);
    }
}
