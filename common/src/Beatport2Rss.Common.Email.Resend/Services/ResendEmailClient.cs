using Beatport2Rss.Common.Email.Resend.Interfaces;
using Beatport2Rss.Common.Email.Resend.Models;

namespace Beatport2Rss.Common.Email.Resend.Services;

internal sealed class ResendEmailClient(global::Resend.IResend resend) :
    IEmailClient
{
    public Task SendAsync(
        EmailMessage emailMessage,
        string? idempotencyKey = null,
        CancellationToken cancellationToken = default)
    {
        var resendEmailMessage = new global::Resend.EmailMessage
        {
            From = emailMessage.Sender,
            To = new global::Resend.EmailAddress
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
