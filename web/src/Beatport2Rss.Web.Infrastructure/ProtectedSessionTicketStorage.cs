using System.Security.Cryptography;

using Beatport2Rss.Web.Application;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Caching.Distributed;

namespace Beatport2Rss.Web.Infrastructure;

internal sealed class ProtectedSessionTicketStorage(
    IDistributedCache cache,
    IDataProtectionProvider protectionProvider,
    TimeProvider clock) : ISessionTicketStorage
{
    private readonly IDataProtector _protector = protectionProvider.CreateProtector("SessionTicketStore");

    public Task WriteAsync(string key, AuthenticationTicket ticket, CancellationToken cancellationToken) =>
        cache.SetAsync(
            key,
            _protector.Protect(TicketSerializer.Default.Serialize(ticket)),
            new DistributedCacheEntryOptions { AbsoluteExpiration = ticket.Properties.ExpiresUtc },
            cancellationToken);

    public Task RemoveAsync(string key, CancellationToken cancellationToken) =>
        cache.RemoveAsync(key, cancellationToken);

    public async Task<AuthenticationTicket?> ReadAsync(string key, CancellationToken cancellationToken)
    {
        var data = await cache.GetAsync(key, cancellationToken);
        if (data is null)
        {
            return null;
        }

        try
        {
            var ticket = TicketSerializer.Default.Deserialize(_protector.Unprotect(data));
            if (ticket?.Properties.ExpiresUtc > clock.GetUtcNow()
                && SessionTicketProperties.HasValidRotationId(ticket.Properties))
            {
                return ticket;
            }

            return null;
        }
        catch (CryptographicException)
        {
            return null;
        }
    }
}
