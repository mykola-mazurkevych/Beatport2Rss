using Microsoft.AspNetCore.Authentication;

namespace Beatport2Rss.Web.Application;

public sealed class SessionRefreshService(
    ISessionTicketStorage storage,
    ISessionClient client,
    ISessionCoordinator coordinator,
    TimeProvider clock)
{
    public async Task<SessionTicketResult> RetrieveAsync(string key, CancellationToken cancellationToken)
    {
        var ticket = await storage.ReadAsync(key, cancellationToken);
        if (ticket is null || !NeedsRefresh(ticket))
        {
            return new(ticket);
        }

        await using var lease = await coordinator.AcquireAsync(key, cancellationToken);

        // Another request may already have rotated the token or removed the ticket.
        ticket = await storage.ReadAsync(key, cancellationToken);
        if (ticket is null || !NeedsRefresh(ticket))
        {
            return new(ticket);
        }

        var properties = ticket.Properties;

        // Finish the rotation even if the browser disconnects after the API issues a new token.
        var result = await client.RefreshAsync(
            SessionTicketProperties.GetRefreshRequest(properties),
            CancellationToken.None);
        if (result.IsRejected)
        {
            await storage.RemoveAsync(key, CancellationToken.None);
            return new(null);
        }

        if (result.Tokens is null)
        {
            return new(null, result.IsUnavailable);
        }

        SetTokens(properties, result.Tokens);
        await storage.WriteAsync(key, ticket, CancellationToken.None);
        return new(ticket);
    }

    public async Task RemoveAsync(string key)
    {
        await using var lease = await coordinator.AcquireAsync(key, CancellationToken.None);
        await storage.RemoveAsync(key, CancellationToken.None);
    }

    public void SetTokens(AuthenticationProperties properties, SessionTokens tokens)
    {
        var refreshAfter = clock.GetUtcNow().AddSeconds(tokens.ExpiresIn - Math.Min(60, tokens.ExpiresIn / 5));
        SessionTicketProperties.SetTokens(properties, tokens, refreshAfter);
    }

    private bool NeedsRefresh(AuthenticationTicket ticket) =>
        clock.GetUtcNow().ToUnixTimeSeconds() >= SessionTicketProperties.GetRefreshAfter(ticket.Properties);
}

public sealed record SessionTicketResult(AuthenticationTicket? Ticket, bool IsUnavailable = false);
