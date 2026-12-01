namespace Beatport2Rss.Common.Email.Models;

public abstract record EmailData(
    string Sender,
    (string emailAddress, string? displayName) Recipient);