using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text.Json;

using Beatport2Rss.Web.Sessions;

using Microsoft.AspNetCore.WebUtilities;

namespace Beatport2Rss.Web.Tags;

internal enum TagPageDirection
{
    Previous,
    Next,
}

internal enum TagMutationResult
{
    Success,
    InvalidName,
    Conflict,
    Missing,
    SessionUnavailable,
    Forbidden,
    Failed,
}

internal sealed class TagClient(HttpClient httpClient, SessionTicketStore sessions)
{
    public async Task<TagPage> ListAsync(ClaimsPrincipal user, string search, TagPageRequest? navigation, CancellationToken cancellationToken)
    {
        var path = "tags?size=20";
        if (!string.IsNullOrWhiteSpace(search))
        {
            path = QueryHelpers.AddQueryString(path, "search", search);
        }

        if (navigation is not null)
        {
            var direction = navigation.Direction == TagPageDirection.Previous ? "previous" : "next";
            path = QueryHelpers.AddQueryString(path, direction, navigation.Cursor);
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        using var response = await SendAsync(user, request, cancellationToken);
        response.EnsureSuccessStatusCode();
        var tags = await response.Content.ReadFromJsonAsync<TagRow[]>(cancellationToken)
            ?? throw new JsonException("Expected a tag list.");

        return new(tags,
            ReadNavigation(response, "X-Page-Previous", TagPageDirection.Previous),
            ReadNavigation(response, "X-Page-Next", TagPageDirection.Next));
    }

    public async Task<TagMutationResult> SaveAsync(ClaimsPrincipal user, string? slug, string name, CancellationToken cancellationToken)
    {
        using var request = slug is null
            ? new HttpRequestMessage(HttpMethod.Post, "tags")
            : new HttpRequestMessage(HttpMethod.Put, $"tags/{Uri.EscapeDataString(slug)}/name");
        request.Content = JsonContent.Create(new { name });
        var expectedStatus = slug is null ? HttpStatusCode.Created : HttpStatusCode.Found;
        return await SendMutationAsync(user, request, expectedStatus, cancellationToken);
    }

    public async Task<TagMutationResult> DeleteAsync(ClaimsPrincipal user, string slug, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Delete, $"tags/{Uri.EscapeDataString(slug)}");
        return await SendMutationAsync(user, request, HttpStatusCode.NoContent, cancellationToken);
    }

    private static TagPageRequest? ReadNavigation(HttpResponseMessage response, string header, TagPageDirection direction)
    {
        var cursor = response.Headers.TryGetValues(header, out var values) ? values.Single() : null;
        return string.IsNullOrEmpty(cursor) ? null : new(direction, cursor);
    }

    private async Task<TagMutationResult> SendMutationAsync(
        ClaimsPrincipal user,
        HttpRequestMessage request,
        HttpStatusCode expectedStatus,
        CancellationToken cancellationToken)
    {
        try
        {
            using var response = await SendAsync(user, request, cancellationToken);
            return response.StatusCode switch
            {
                var status when status == expectedStatus => TagMutationResult.Success,
                HttpStatusCode.BadRequest => TagMutationResult.InvalidName,
                HttpStatusCode.Conflict => TagMutationResult.Conflict,
                HttpStatusCode.NotFound => TagMutationResult.Missing,
                HttpStatusCode.Unauthorized => TagMutationResult.SessionUnavailable,
                HttpStatusCode.Forbidden => TagMutationResult.Forbidden,
                _ => TagMutationResult.Failed,
            };
        }
        catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.Unauthorized)
        {
            return TagMutationResult.SessionUnavailable;
        }
    }

    private async Task<HttpResponseMessage> SendAsync(ClaimsPrincipal user, HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var accessToken = await sessions.GetAccessTokenAsync(user, cancellationToken);
        if (string.IsNullOrEmpty(accessToken))
        {
            throw new HttpRequestException("The web session is unavailable.", null, HttpStatusCode.Unauthorized);
        }

        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        request.Headers.Add("Api-Version", "1.0");
        return await httpClient.SendAsync(request, cancellationToken);
    }
}

internal sealed record TagRow(string Name, string Slug);

internal sealed record TagPage(TagRow[] Tags, TagPageRequest? Previous, TagPageRequest? Next);

internal sealed record TagPageRequest(TagPageDirection Direction, string Cursor);
