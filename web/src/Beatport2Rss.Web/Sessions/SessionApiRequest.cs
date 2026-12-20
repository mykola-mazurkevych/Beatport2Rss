using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;

namespace Beatport2Rss.Web.Sessions;

internal static class SessionApiRequest
{
    public static async Task AuthorizeAsync(
        SessionTicketStore sessions,
        ClaimsPrincipal user,
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var token = await sessions.GetAccessTokenAsync(user, cancellationToken);
        if (string.IsNullOrEmpty(token))
        {
            throw new HttpRequestException("The web session is unavailable.", null, HttpStatusCode.Unauthorized);
        }

        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Add("Api-Version", "1.0");
    }
}
