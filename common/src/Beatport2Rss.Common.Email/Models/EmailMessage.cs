namespace Beatport2Rss.Common.Email.Models;

public sealed record EmailMessage(
    string Sender,
    EmailRecipient Recipient,
    EmailContent Content);