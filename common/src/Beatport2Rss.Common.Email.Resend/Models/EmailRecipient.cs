namespace Beatport2Rss.Common.Email.Resend.Models;

internal sealed record EmailRecipient(
    string Address,
    string? DisplayName = null);
