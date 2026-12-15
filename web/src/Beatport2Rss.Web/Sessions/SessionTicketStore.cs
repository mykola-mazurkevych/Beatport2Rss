using System.Globalization;
using System.Security.Cryptography;

using Beatport2Rss.Common.Miscellaneous.Interfaces;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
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
    private static readonly object LogoutKey = new();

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
            ? ReadForLogoutAsync(key, httpContext, cancellationToken)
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

    public async Task<string?> EnqueueLogoutAsync(HttpContext context, SessionRevocationQueue queue)
    {
        if (context.Items[LogoutKey] is not string key)
        {
            return null;
        }

        var gate = GetLock(key);
        await gate.WaitAsync();
        try
        {
            var ticket = await ReadAsync(key, CancellationToken.None);
            if (ticket is null)
            {
                return null;
            }

            await queue.EnqueueAsync(key, ticket);
            await cache.RemoveAsync(key, CancellationToken.None);
            return key;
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

    private static bool IsActivityCandidate(HttpContext context) =>
        HttpMethods.IsGet(context.Request.Method)
        && context.GetEndpoint()?.Metadata.GetMetadata<IAuthorizeData>() is not null
        && !context.Request.Headers.ContainsKey("Purpose")
        && !context.Request.Headers.ContainsKey("Sec-Purpose")
        && (!context.Request.Headers.TryGetValue("Sec-Fetch-Dest", out var destination) || destination == "document");

    private async Task<AuthenticationTicket?> RetrieveCoreAsync(string key, HttpContext? context, CancellationToken cancellationToken)
    {
        var isAppRequest = context?.Request.Path.StartsWithSegments("/app", StringComparison.OrdinalIgnoreCase) == true;
        if (!isAppRequest)
        {
            var current = await ReadAsync(key, cancellationToken);
            if (current is null || !NeedsRefresh(current))
            {
                return current;
            }
        }

        var gate = GetLock(key);
        await gate.WaitAsync(cancellationToken);
        try
        {
            // Another request may already have rotated the refresh token.
            var ticket = await ReadAsync(key, cancellationToken);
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
                    return await RejectTicketAsync(key);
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
                    return await RejectTicketAsync(key);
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

                if (IsActivityCandidate(context))
                {
                    context.Response.OnCompleted(() => RecordActivityAsync(key, context));
                }
            }

            return ticket;
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task<AuthenticationTicket?> ReadForLogoutAsync(string key, HttpContext context, CancellationToken cancellationToken)
    {
        var ticket = await ReadAsync(key, cancellationToken);
        if (ticket is not null)
        {
            context.Items[LogoutKey] = key;
        }

        return ticket;
    }

    private async Task RecordActivityAsync(string key, HttpContext context)
    {
        if (context.Response.StatusCode != StatusCodes.Status200OK || context.RequestAborted.IsCancellationRequested)
        {
            return;
        }

        var gate = GetLock(key);
        await gate.WaitAsync();
        try
        {
            var ticket = await ReadAsync(key, CancellationToken.None);
            if (ticket is null)
            {
                return;
            }

            var now = clock.UtcNow;
            var result = await client.RecordActivityAsync(ticket.Properties.Items["access_token"]!, CancellationToken.None);
            if (result.IsRejected)
            {
                await cache.RemoveAsync(key, CancellationToken.None);
            }
            else if (!result.IsUnavailable)
            {
                SetIdleExpiration(ticket.Properties, now);
                if (GetExpiration(ticket.Properties) > clock.UtcNow)
                {
                    await RenewAsync(key, ticket);
                }
            }
        }
        finally
        {
            gate.Release();
        }
    }

    private SemaphoreSlim GetLock(string key) => _locks[(uint)StringComparer.Ordinal.GetHashCode(key) % _locks.Length];

    private async Task<AuthenticationTicket?> RejectTicketAsync(string key)
    {
        await cache.RemoveAsync(key, CancellationToken.None);
        return null;
    }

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
