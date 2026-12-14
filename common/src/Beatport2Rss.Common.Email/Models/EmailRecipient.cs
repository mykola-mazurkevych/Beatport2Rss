namespace Beatport2Rss.Common.Email.Models;

internal sealed record EmailRecipient(
    string Address,
    string? DisplayName = null);
