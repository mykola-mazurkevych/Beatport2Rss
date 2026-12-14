using Beatport2Rss.Common.Email.Interfaces;
using Beatport2Rss.Common.Email.Models;

namespace Beatport2Rss.Common.Email.Services;

internal sealed class ResendEmailClient(Resend.IResend resend) :
    IEmailClient
{
    public Task SendAsync(
        EmailMessage emailMessage,
        string? idempotencyKey = null,
        CancellationToken cancellationToken = default)
    {
        var resendEmailMessage = new Resend.EmailMessage
        {
            From = emailMessage.Sender,
            To = new Resend.EmailAddress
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
