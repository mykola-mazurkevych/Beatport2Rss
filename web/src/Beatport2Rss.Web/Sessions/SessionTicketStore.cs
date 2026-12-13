using System.Globalization;
using System.Security.Cryptography;

using Beatport2Rss.Common.Miscellaneous.Interfaces;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Caching.Distributed;

namespace Beatport2Rss.Web.Sessions;

internal sealed class SessionTicketStore(
    IDistributedCache cache,
    IDataProtectionProvider protectionProvider,
    SessionClient client,
    IClock clock) : ITicketStore, IDisposable
{
    private readonly IDataProtector _protector = protectionProvider.CreateProtector(nameof(SessionTicketStore));
    // Bound memory while serializing refresh and removal for each session in this Web instance.
    private readonly SemaphoreSlim[] _locks = Enumerable.Range(0, 128).Select(_ => new SemaphoreSlim(1)).ToArray();

    public async Task<string> StoreAsync(AuthenticationTicket ticket)
    {
        var key = $"session:{Guid.NewGuid():N}";
        await RenewAsync(key, ticket);
        return key;
    }

    public Task RenewAsync(string key, AuthenticationTicket ticket) =>
        cache.SetAsync(
            key,
            _protector.Protect(TicketSerializer.Default.Serialize(ticket)),
            new DistributedCacheEntryOptions { AbsoluteExpiration = ticket.Properties.ExpiresUtc });

    public Task<AuthenticationTicket?> RetrieveAsync(string key) => RetrieveAsync(key, CancellationToken.None);

    public Task<AuthenticationTicket?> RetrieveAsync(string key, HttpContext context, CancellationToken cancellationToken) =>
        HttpMethods.IsPost(context.Request.Method) && context.Request.Path.StartsWithSegments("/logout", StringComparison.OrdinalIgnoreCase)
            ? ReadAsync(key, cancellationToken)
            : RetrieveAsync(key, cancellationToken);

    public async Task<AuthenticationTicket?> RetrieveAsync(string key, CancellationToken cancellationToken)
    {
        var ticket = await ReadAsync(key, cancellationToken);
        if (ticket is null || !NeedsRefresh(ticket))
        {
            return ticket;
        }

        var gate = GetLock(key);
        await gate.WaitAsync(cancellationToken);
        try
        {
            // Another request may already have rotated the refresh token.
            ticket = await ReadAsync(key, cancellationToken);
            if (ticket is null || !NeedsRefresh(ticket))
            {
                return ticket;
            }

            var properties = ticket.Properties;
            // Tickets issued before rotation IDs were introduced need one persisted before the first attempt.
            if (!properties.Items.TryGetValue("rotation_id", out var rotationId) || rotationId is null)
            {
                rotationId = Guid.NewGuid().ToString("D");
                properties.Items["rotation_id"] = rotationId;
                await RenewAsync(key, ticket);
            }

            // Finish the rotation even if the browser disconnects after the API issues a new token.
            var result = await client.RefreshAsync(
                properties.Items["access_token"]!, properties.Items["refresh_token"]!, rotationId, CancellationToken.None);
            if (result.IsRejected)
            {
                await cache.RemoveAsync(key, CancellationToken.None);
                return null;
            }

            if (result.Tokens is null)
            {
                return null;
            }

            SetTokens(properties, result.Tokens);
            await RenewAsync(key, ticket);
            return ticket;
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task RemoveAsync(string key)
    {
        var gate = GetLock(key);
        await gate.WaitAsync();
        try
        {
            await cache.RemoveAsync(key);
        }
        finally
        {
            gate.Release();
        }
    }

    public void SetTokens(AuthenticationProperties properties, SessionTokens tokens)
    {
        properties.Items["access_token"] = tokens.AccessToken;
        properties.Items["refresh_token"] = tokens.RefreshToken;
        properties.Items["rotation_id"] = Guid.NewGuid().ToString("D");
        var refreshAfter = clock.UtcNow.AddSeconds(tokens.ExpiresIn - Math.Min(60, tokens.ExpiresIn / 5));
        properties.Items["refresh_after"] = refreshAfter.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
    }

    public void Dispose()
    {
        foreach (var gate in _locks)
        {
            gate.Dispose();
        }
    }

    private SemaphoreSlim GetLock(string key) => _locks[(uint)StringComparer.Ordinal.GetHashCode(key) % _locks.Length];

    private bool NeedsRefresh(AuthenticationTicket ticket) =>
        clock.UtcNow.ToUnixTimeSeconds() >= long.Parse(ticket.Properties.Items["refresh_after"]!, CultureInfo.InvariantCulture);

    private async Task<AuthenticationTicket?> ReadAsync(string key, CancellationToken cancellationToken)
    {
        var data = await cache.GetAsync(key, cancellationToken);
        if (data is null)
        {
            return null;
        }

        try
        {
            var ticket = TicketSerializer.Default.Deserialize(_protector.Unprotect(data));
            return ticket?.Properties.ExpiresUtc > clock.UtcNow ? ticket : null;
        }
        catch (CryptographicException)
        {
            return null;
        }
    }
}