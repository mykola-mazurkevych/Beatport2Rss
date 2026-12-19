using System.Security.Claims;

using Beatport2Rss.Web.Application;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace Beatport2Rss.Web.Sessions;

internal sealed class SessionTicketStore(
    ISessionTicketStorage storage,
    SessionRefreshService refresh) : ITicketStore
{
    private const string SessionKeyClaim = "beatport2rss:web-session-key";

    public async Task<string> StoreAsync(AuthenticationTicket ticket)
    {
        var key = $"session:{Guid.NewGuid():N}";
        await RenewAsync(key, ticket);
        return key;
    }

    public Task RenewAsync(string key, AuthenticationTicket ticket) =>
        storage.WriteAsync(key, ticket, CancellationToken.None);

    public Task<AuthenticationTicket?> RetrieveAsync(string key) => RetrieveAsync(key, CancellationToken.None);

    public async Task<AuthenticationTicket?> RetrieveAsync(string key, HttpContext httpContext, CancellationToken cancellationToken)
    {
        var ticket = HttpMethods.IsPost(httpContext.Request.Method) && httpContext.Request.Path.StartsWithSegments("/logout", StringComparison.OrdinalIgnoreCase)
            ? await storage.ReadAsync(key, cancellationToken)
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
        return ticket is null ? null : SessionTicketProperties.GetAccessToken(ticket.Properties);
    }

    public Task RemoveAsync(string key) => refresh.RemoveAsync(key);

    private async Task<AuthenticationTicket?> RetrieveCoreAsync(string key, HttpContext? context, CancellationToken cancellationToken)
    {
        var result = await refresh.RetrieveAsync(key, cancellationToken);
        if (context is not null && result.IsUnavailable)
        {
            SessionCookieEvents.MarkUnavailable(context);
        }

        return result.Ticket;
    }
}
