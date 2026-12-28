using System.Net;
using System.Security.Claims;
using System.Text.Json;

using Beatport2Rss.Web.Sessions;

using Microsoft.AspNetCore.WebUtilities;

namespace Beatport2Rss.Web.Subscriptions;

internal sealed class SubscriptionClient(HttpClient httpClient, SessionTicketStore sessions)
{
    public async Task<SubscriptionPage> SearchAsync(
        ClaimsPrincipal user, SubscriptionSearch search, SubscriptionCursor? cursor, CancellationToken cancellationToken)
    {
        var path = QueryHelpers.AddQueryString("subscriptions", new Dictionary<string, string?>
        {
            ["search"] = search.Name,
            ["filterRequest"] = search.Type,
            ["size"] = "20",
        });
        if (cursor is not null)
        {
            path = QueryHelpers.AddQueryString(path, cursor.Parameter, cursor.Value);
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        using var response = await SendAsync(user, request, cancellationToken);
        response.EnsureSuccessStatusCode();

        var hits = await response.Content.ReadFromJsonAsync<SubscriptionHit[]>(cancellationToken);
        if (hits is null || hits.Any(hit => hit is null || string.IsNullOrWhiteSpace(hit.Name) ||
            !string.Equals(hit.Type, search.Type, StringComparison.OrdinalIgnoreCase) || hit.BeatportId <= 0))
        {
            throw new JsonException("Invalid subscription search results.");
        }

        return new SubscriptionPage(hits, ReadCursor(response, "X-Page-Previous", "previous"), ReadCursor(response, "X-Page-Next", "next"));
    }

    public async Task RequestAsync(ClaimsPrincipal user, SubscriptionHit hit, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "subscriptions");
        request.Content = JsonContent.Create(new { hit.Type, hit.BeatportId });
        using var response = await SendAsync(user, request, cancellationToken);
        if (response.StatusCode != HttpStatusCode.Accepted)
        {
            throw new HttpRequestException("Unexpected subscription request response.", null, response.StatusCode);
        }
    }

    private static SubscriptionCursor? ReadCursor(HttpResponseMessage response, string header, string parameter)
    {
        var value = response.Headers.TryGetValues(header, out var values) ? values.FirstOrDefault() : null;
        return string.IsNullOrWhiteSpace(value) ? null : new SubscriptionCursor(parameter, value);
    }

    private async Task<HttpResponseMessage> SendAsync(ClaimsPrincipal user, HttpRequestMessage request, CancellationToken cancellationToken)
    {
        await SessionApiRequest.AuthorizeAsync(sessions, user, request, cancellationToken);
        return await httpClient.SendAsync(request, cancellationToken);
    }
}

internal sealed record SubscriptionSearch(string Name, string Type);
internal sealed record SubscriptionHit(string Name, string Type, int BeatportId);
internal sealed record SubscriptionPage(SubscriptionHit[] Hits, SubscriptionCursor? Previous, SubscriptionCursor? Next);
internal sealed record SubscriptionCursor(string Parameter, string Value);
