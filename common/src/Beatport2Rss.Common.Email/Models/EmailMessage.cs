namespace Beatport2Rss.Common.Email.Models;

internal sealed record EmailMessage(
    string Sender,
    EmailRecipient Recipient,
    EmailContent Content);
