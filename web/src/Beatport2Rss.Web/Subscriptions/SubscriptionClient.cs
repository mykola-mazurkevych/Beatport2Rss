using System.Globalization;
using System.Net;
using System.Security.Claims;
using System.Text.Json;

using Beatport2Rss.Web.Sessions;

using Microsoft.AspNetCore.WebUtilities;

namespace Beatport2Rss.Web.Subscriptions;

internal sealed class SubscriptionClient(HttpClient httpClient, SessionTicketStore sessions)
{
    public async Task<SubscriptionPage> SearchAsync(
        ClaimsPrincipal user, SubscriptionSearch search, int pageNumber, CancellationToken cancellationToken)
    {
        var path = QueryHelpers.AddQueryString("subscriptions", new Dictionary<string, string?>
        {
            ["search"] = search.Name,
            ["type"] = search.Type,
            ["pageNumber"] = pageNumber.ToString(CultureInfo.InvariantCulture),
            ["size"] = "20",
        });

        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        using var response = await SendAsync(user, request, cancellationToken);
        response.EnsureSuccessStatusCode();

        var hits = await response.Content.ReadFromJsonAsync<SubscriptionHit[]>(cancellationToken);
        if (hits is null || hits.Any(hit => hit is null || string.IsNullOrWhiteSpace(hit.Name) ||
            !string.Equals(hit.Type, search.Type, StringComparison.OrdinalIgnoreCase) || hit.BeatportId <= 0))
        {
            throw new JsonException("Invalid subscription search results.");
        }

        var currentPage = ReadPageHeader(response, "X-Page-Number", minimum: 1);
        var totalPages = ReadPageHeader(response, "X-Page-Total-Count", minimum: 0);
        return new SubscriptionPage(hits, currentPage, totalPages);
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

    private static int ReadPageHeader(HttpResponseMessage response, string header, int minimum)
    {
        var value = response.Headers.TryGetValues(header, out var values) ? values.FirstOrDefault() : null;
        if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number) || number < minimum)
        {
            throw new JsonException($"Invalid subscription pagination header '{header}'.");
        }

        return number;
    }

    private async Task<HttpResponseMessage> SendAsync(ClaimsPrincipal user, HttpRequestMessage request, CancellationToken cancellationToken)
    {
        await SessionApiRequest.AuthorizeAsync(sessions, user, request, cancellationToken);
        return await httpClient.SendAsync(request, cancellationToken);
    }
}

internal sealed record SubscriptionSearch(string Name, string Type);
internal sealed record SubscriptionHit(string Name, string Type, int BeatportId);
internal sealed record SubscriptionPage(SubscriptionHit[] Hits, int PageNumber, int TotalPages)
{
    public int? PreviousPageNumber => PageNumber > 1 ? PageNumber - 1 : null;
    public int? NextPageNumber => PageNumber < TotalPages ? PageNumber + 1 : null;
}
