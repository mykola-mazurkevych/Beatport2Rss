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
    private const string IdleExpirationKey = "idle_expiration";
    private const string IdleTimeoutInDaysKey = "idle_timeout_days";

    private readonly IDataProtector _protector = protectionProvider.CreateProtector(nameof(SessionTicketStore));

    // Bound memory while serializing refresh and removal for each session in this Web instance.
    private readonly SemaphoreSlim[] _locks = [.. Enumerable.Range(0, 128).Select(_ => new SemaphoreSlim(1))];

    public AuthenticationProperties? CreateProperties(PersistentSessionPolicy? policy)
    {
        var properties = new AuthenticationProperties { IsPersistent = policy is not null };
        if (policy is not null)
        {
            var now = clock.UtcNow;
            if (policy.AbsoluteExpiresAt <= now)
            {
                return null;
            }

            properties.IssuedUtc = now;
            properties.ExpiresUtc = policy.AbsoluteExpiresAt;
            properties.SetString(IdleTimeoutInDaysKey, policy.IdleTimeoutInDays.ToString(CultureInfo.InvariantCulture));
            SetIdleExpiration(properties, now);
        }

        return properties;
    }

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
            new DistributedCacheEntryOptions { AbsoluteExpiration = GetExpiration(ticket.Properties) });

    public Task<AuthenticationTicket?> RetrieveAsync(string key) => RetrieveAsync(key, CancellationToken.None);

    public Task<AuthenticationTicket?> RetrieveAsync(string key, HttpContext httpContext, CancellationToken cancellationToken) =>
        HttpMethods.IsPost(httpContext.Request.Method) && httpContext.Request.Path.StartsWithSegments("/logout", StringComparison.OrdinalIgnoreCase)
            ? ReadAsync(key, cancellationToken)
            : RetrieveCoreAsync(key, httpContext, cancellationToken);

    public Task<AuthenticationTicket?> RetrieveAsync(string key, CancellationToken cancellationToken) =>
        RetrieveCoreAsync(key, null, cancellationToken);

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

    private static void SetIdleExpiration(AuthenticationProperties properties, DateTimeOffset now)
    {
        var deadline = properties.ExpiresUtc!.Value;
        var idleDays = int.Parse(properties.GetString(IdleTimeoutInDaysKey)!, CultureInfo.InvariantCulture);
        var idleExpiration = (deadline - now).TotalDays <= idleDays ? deadline : now.AddDays(idleDays);
        properties.SetString(IdleExpirationKey, idleExpiration.ToString("O", CultureInfo.InvariantCulture));
    }

    private static DateTimeOffset? GetExpiration(AuthenticationProperties properties)
    {
        var absolute = properties.ExpiresUtc;
        if (!properties.IsPersistent)
        {
            return absolute;
        }

        if (absolute is not { } deadline
            || !int.TryParse(properties.GetString(IdleTimeoutInDaysKey), CultureInfo.InvariantCulture, out var idleDays)
            || idleDays <= 0
            || !DateTimeOffset.TryParseExact(properties.GetString(IdleExpirationKey), "O", CultureInfo.InvariantCulture, DateTimeStyles.None, out var idle))
        {
            return null;
        }

        return idle < deadline ? idle : deadline;
    }

    private async Task<AuthenticationTicket?> RetrieveCoreAsync(string key, HttpContext? context, CancellationToken cancellationToken)
    {
        var ticket = await ReadAsync(key, cancellationToken);
        var isAppRequest = context?.Request.Path.StartsWithSegments("/app", StringComparison.OrdinalIgnoreCase) == true;
        if (ticket is null || (!NeedsRefresh(ticket) && !(ticket.Properties.IsPersistent && isAppRequest)))
        {
            return ticket;
        }

        var gate = GetLock(key);
        await gate.WaitAsync(cancellationToken);
        try
        {
            // Another request may already have rotated the refresh token.
            ticket = await ReadAsync(key, cancellationToken);
            if (ticket is null)
            {
                return null;
            }

            var properties = ticket.Properties;
            if (NeedsRefresh(ticket))
            {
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

                if (GetExpiration(properties) <= clock.UtcNow)
                {
                    await cache.RemoveAsync(key, CancellationToken.None);
                    return null;
                }

                SetTokens(properties, result.Tokens);
                await RenewAsync(key, ticket);
            }

            if (properties.IsPersistent && isAppRequest && context is not null)
            {
                var validation = await client.GetCurrentAsync(properties.Items["access_token"]!, cancellationToken);
                if (validation.IsRejected)
                {
                    await cache.RemoveAsync(key, CancellationToken.None);
                    return null;
                }

                if (validation.IsUnavailable)
                {
                    SessionCookieEvents.MarkUnavailable(context);
                    return null;
                }

                var now = clock.UtcNow;
                if (GetExpiration(properties) <= now)
                {
                    return null;
                }

                if (HttpMethods.IsGet(context.Request.Method)
                    && !context.Request.Headers.ContainsKey("Purpose")
                    && !context.Request.Headers.ContainsKey("Sec-Purpose"))
                {
                    SetIdleExpiration(properties, now);
                    await RenewAsync(key, ticket);
                }
            }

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
            if (ticket is not null && GetExpiration(ticket.Properties) > clock.UtcNow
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
