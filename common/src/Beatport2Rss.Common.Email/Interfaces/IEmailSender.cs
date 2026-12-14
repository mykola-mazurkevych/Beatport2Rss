using Beatport2Rss.Common.Email.Models;

namespace Beatport2Rss.Common.Email.Interfaces;

public interface IEmailSender
{
    public Task SendAsync<TEmailData>(
        TEmailData emailData,
        string? idempotencyKey = null,
        CancellationToken cancellationToken = default)
        where TEmailData : EmailData;
}
