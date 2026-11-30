using Beatport2Rss.Common.Email.Models;

namespace Beatport2Rss.Common.Email.Interfaces;

public interface IEmailClient
{
    Task SendAsync(
        EmailMessage emailMessage,
        string? idempotencyKey = null,
        CancellationToken cancellationToken = default);
}