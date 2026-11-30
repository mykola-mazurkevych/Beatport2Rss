namespace Beatport2Rss.Common.Email.Models;

public sealed record EmailRecipient(
    string Address,
    string? DisplayName = null);