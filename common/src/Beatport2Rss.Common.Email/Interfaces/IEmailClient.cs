using Beatport2Rss.Common.Email.Models;

namespace Beatport2Rss.Common.Email.Interfaces;

internal interface IEmailClient
{
    Task SendAsync(
        EmailMessage emailMessage,
        string? idempotencyKey = null,
        CancellationToken cancellationToken = default);
}
