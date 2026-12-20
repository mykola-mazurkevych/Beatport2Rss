using Beatport2Rss.Common.Email.Resend.Models;

namespace Beatport2Rss.Common.Email.Resend.Interfaces;

internal interface IEmailClient
{
    Task SendAsync(
        EmailMessage emailMessage,
        string? idempotencyKey = null,
        CancellationToken cancellationToken = default);
}
