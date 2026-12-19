using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text.Json;

using Beatport2Rss.Web.Sessions;

using Microsoft.AspNetCore.WebUtilities;

namespace Beatport2Rss.Web.Tags;

internal sealed class TagClient(HttpClient httpClient, SessionTicketStore sessions)
{
    public async Task<TagPage> ListAsync(ClaimsPrincipal user, string search, string? direction, string? cursor, CancellationToken cancellationToken)
    {
        var path = "tags?size=20";
        if (!string.IsNullOrWhiteSpace(search))
        {
            path = QueryHelpers.AddQueryString(path, "search", search);
        }

        if (direction is not null && cursor is not null)
        {
            path = QueryHelpers.AddQueryString(path, direction, cursor);
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        using var response = await SendAsync(user, request, cancellationToken);
        response.EnsureSuccessStatusCode();
        var tags = await response.Content.ReadFromJsonAsync<TagRow[]>(cancellationToken)
            ?? throw new JsonException("Expected a tag list.");

        return new(tags, ReadCursor(response, "X-Page-Previous"), ReadCursor(response, "X-Page-Next"));
    }

    public async Task<HttpStatusCode> SaveAsync(ClaimsPrincipal user, string? slug, string name, CancellationToken cancellationToken)
    {
        using var request = slug is null
            ? new HttpRequestMessage(HttpMethod.Post, "tags")
            : new HttpRequestMessage(HttpMethod.Put, $"tags/{Uri.EscapeDataString(slug)}/name");
        request.Content = JsonContent.Create(new { name });
        using var response = await SendAsync(user, request, cancellationToken);
        return response.StatusCode;
    }

    public async Task<HttpStatusCode> DeleteAsync(ClaimsPrincipal user, string slug, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Delete, $"tags/{Uri.EscapeDataString(slug)}");
        using var response = await SendAsync(user, request, cancellationToken);
        return response.StatusCode;
    }

    private static string? ReadCursor(HttpResponseMessage response, string header) =>
        response.Headers.TryGetValues(header, out var values) ? values.Single() : null;

    private async Task<HttpResponseMessage> SendAsync(ClaimsPrincipal user, HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var key = user.FindFirstValue(SessionTicketStore.SessionKeyClaim);
        var ticket = user.Identity?.IsAuthenticated == true && key is not null
            ? await sessions.RetrieveAsync(key, cancellationToken)
            : null;
        if (ticket is null || !ticket.Properties.Items.TryGetValue("access_token", out var accessToken) || string.IsNullOrEmpty(accessToken))
        {
            throw new HttpRequestException("The web session is unavailable.", null, HttpStatusCode.Unauthorized);
        }

        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        request.Headers.Add("Api-Version", "1.0");
        return await httpClient.SendAsync(request, cancellationToken);
    }
}

internal sealed record TagRow(string Name, string Slug);

internal sealed record TagPage(TagRow[] Tags, string? Previous, string? Next);
