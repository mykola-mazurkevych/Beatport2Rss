using System.Globalization;
using System.Security.Claims;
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
    private const string SessionKeyClaim = "beatport2rss:web-session-key";

    private readonly IDataProtector _protector = protectionProvider.CreateProtector(nameof(SessionTicketStore));

    // Bound memory while serializing refresh and removal for each session in this Web instance.
    private readonly SemaphoreSlim[] _locks = [.. Enumerable.Range(0, 128).Select(_ => new SemaphoreSlim(1))];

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

    public async Task<AuthenticationTicket?> RetrieveAsync(string key, HttpContext httpContext, CancellationToken cancellationToken)
    {
        var ticket = HttpMethods.IsPost(httpContext.Request.Method) && httpContext.Request.Path.StartsWithSegments("/logout", StringComparison.OrdinalIgnoreCase)
            ? await ReadAsync(key, cancellationToken)
            : await RetrieveCoreAsync(key, httpContext, cancellationToken);

        if (ticket?.Principal.Identity is ClaimsIdentity identity
            && !identity.HasClaim(claim => claim.Type == SessionKeyClaim))
        {
            identity.AddClaim(new Claim(SessionKeyClaim, key));
        }

        return ticket;
    }

    public Task<AuthenticationTicket?> RetrieveAsync(string key, CancellationToken cancellationToken) =>
        RetrieveCoreAsync(key, null, cancellationToken);

    public async Task<string?> GetAccessTokenAsync(ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var key = user.FindFirstValue(SessionKeyClaim);
        if (user.Identity?.IsAuthenticated != true || key is null)
        {
            return null;
        }

        var ticket = await RetrieveAsync(key, cancellationToken);
        return ticket is not null && ticket.Properties.Items.TryGetValue("access_token", out var token) ? token : null;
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

    private async Task<AuthenticationTicket?> RetrieveCoreAsync(string key, HttpContext? context, CancellationToken cancellationToken)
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

            // Finish the rotation even if the browser disconnects after the API issues a new token.
            var result = await client.RefreshAsync(
                properties.Items["access_token"]!, properties.Items["refresh_token"]!, properties.Items["rotation_id"]!, CancellationToken.None);
            if (result.IsRejected)
            {
                await cache.RemoveAsync(key, CancellationToken.None);
                return null;
            }

            if (result.Tokens is null)
            {
                if (context is not null && result.IsUnavailable)
                {
                    SessionCookieEvents.MarkUnavailable(context);
                }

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
            if (ticket?.Properties.ExpiresUtc > clock.UtcNow
                && ticket.Properties.Items.TryGetValue("rotation_id", out var value)
                && Guid.TryParseExact(value, "D", out var rotationId)
                && rotationId != Guid.Empty)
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
