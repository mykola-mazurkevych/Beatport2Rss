using Beatport2Rss.Common.Email.Resend.Interfaces;

using Resend;

namespace Beatport2Rss.Common.Email.Resend.Services;

internal sealed class ResendEmailClient(IResend resend) :
    IEmailClient
{
    public Task SendAsync(
        Beatport2Rss.Common.Email.Resend.Models.EmailMessage emailMessage,
        string? idempotencyKey = null,
        CancellationToken cancellationToken = default)
    {
        var resendEmailMessage = new EmailMessage
        {
            From = emailMessage.Sender,
            To = new EmailAddress
            {
                Email = emailMessage.Recipient.Address,
                DisplayName = emailMessage.Recipient.DisplayName,
            },
            Subject = emailMessage.Content.Subject,
            HtmlBody = emailMessage.Content.HtmlBody,
            TextBody = emailMessage.Content.TextBody,
        };

        return string.IsNullOrEmpty(idempotencyKey)
            ? resend.EmailSendAsync(resendEmailMessage, cancellationToken)
            : resend.EmailSendAsync(idempotencyKey, resendEmailMessage, cancellationToken);
    }
}
