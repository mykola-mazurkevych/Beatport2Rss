using System.Net;
using System.Security.Claims;
using System.Text.Json;

using Beatport2Rss.Web.Sessions;

using Microsoft.AspNetCore.WebUtilities;

namespace Beatport2Rss.Web.Feeds;

internal sealed class FeedClient(HttpClient httpClient, SessionTicketStore sessions)
{
    public static bool IsOperationError(Exception error) =>
        error is HttpRequestException or JsonException or OperationCanceledException or StackExchange.Redis.RedisException;

    public static string ErrorKey(Exception error, bool creating = false) =>
        (error as HttpRequestException)?.StatusCode switch
        {
            HttpStatusCode.BadRequest => "FeedInvalidName",
            HttpStatusCode.Conflict => "FeedDuplicate",
            HttpStatusCode.NotFound => "FeedMissing",
            HttpStatusCode.Unauthorized => "SessionUnavailable",
            HttpStatusCode.Forbidden when creating => "FeedCreateForbidden",
            HttpStatusCode.Forbidden => "FeedMissing",
            _ => "FeedError",
        };

    public async Task<FeedPage> ListAsync(ClaimsPrincipal user, FeedPageRequest? navigation, CancellationToken token)
    {
        var path = "feeds?size=20";
        if (navigation is not null)
        {
            var parameter = navigation.Direction == FeedPageDirection.Previous ? "previous" : "next";
            path = QueryHelpers.AddQueryString(path, parameter, navigation.Cursor);
        }

        using var response = await SendAsync(user, HttpMethod.Get, path, HttpStatusCode.OK, token);
        return new(
            await ReadAsync<FeedRow[]>(response, token),
            Cursor(response, "X-Page-Previous", FeedPageDirection.Previous),
            Cursor(response, "X-Page-Next", FeedPageDirection.Next));
    }

    public async Task<FeedDetails> GetAsync(ClaimsPrincipal user, string slug, CancellationToken token)
    {
        using var response = await SendAsync(user, HttpMethod.Get, Path(slug), HttpStatusCode.OK, token);
        return await ReadAsync<FeedDetails>(response, token);
    }

    public async Task<string> CreateAsync(ClaimsPrincipal user, string name, CancellationToken token)
    {
        using var response = await SendAsync(
            user,
            HttpMethod.Post,
            "feeds",
            HttpStatusCode.Created,
            token,
            new { name, isActive = true });
        return ReadSlug(response);
    }

    public async Task<string> RenameAsync(ClaimsPrincipal user, string slug, string name, bool updateSlug, CancellationToken token)
    {
        var feed = await GetAsync(user, slug, token);
        using var response = await SendAsync(
            user,
            HttpMethod.Put,
            Path(slug),
            HttpStatusCode.Found,
            token,
            new { name, feed.AuthorName, feed.Description, feed.IsActive, updateSlug });
        return ReadSlug(response);
    }

    public async Task DeleteAsync(ClaimsPrincipal user, string slug, CancellationToken token)
    {
        using var response = await SendAsync(user, HttpMethod.Delete, Path(slug), HttpStatusCode.NoContent, token);
    }

    private static string Path(string slug) => $"feeds/{Uri.EscapeDataString(slug)}";

    private static FeedPageRequest? Cursor(HttpResponseMessage response, string name, FeedPageDirection direction)
    {
        var cursor = response.Headers.TryGetValues(name, out var values) ? values.SingleOrDefault() : null;
        return string.IsNullOrEmpty(cursor) ? null : new(direction, cursor);
    }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response, CancellationToken token) =>
        await response.Content.ReadFromJsonAsync<T>(token) ?? throw new JsonException("Missing feed response.");

    private string ReadSlug(HttpResponseMessage response)
    {
        var location = response.Headers.Location ?? throw new JsonException("Missing feed location.");
        var address = new Uri(httpClient.BaseAddress!, location);
        return Uri.UnescapeDataString(address.Segments[^1]);
    }

    private async Task<HttpResponseMessage> SendAsync(
        ClaimsPrincipal user, HttpMethod method, string path, HttpStatusCode expected, CancellationToken token, object? body = null)
    {
        using var request = new HttpRequestMessage(method, path);
        await SessionApiRequest.AuthorizeAsync(sessions, user, request, token);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        var response = await httpClient.SendAsync(request, token);
        if (response.StatusCode != expected)
        {
            var status = response.StatusCode;
            response.Dispose();
            throw new HttpRequestException("Unexpected feed API response.", null, status);
        }

        return response;
    }
}

internal sealed record FeedRow(string Name, string Slug);
internal sealed record FeedDetails(string Name, string Slug, string? AuthorName, string? Description, bool IsActive);
internal sealed record FeedPage(FeedRow[] Feeds, FeedPageRequest? Previous, FeedPageRequest? Next);
internal sealed record FeedPageRequest(FeedPageDirection Direction, string Cursor);
internal sealed record PublicFeedAddress(Uri BaseAddress)
{
    public string RssUrl(string slug) => new Uri(BaseAddress, $"feeds/{Uri.EscapeDataString(slug)}/rss").AbsoluteUri;
}
