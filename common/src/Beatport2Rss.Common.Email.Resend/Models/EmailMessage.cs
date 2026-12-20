namespace Beatport2Rss.Common.Email.Resend.Models;

internal sealed record EmailMessage(
    string Sender,
    EmailRecipient Recipient,
    EmailContent Content);
