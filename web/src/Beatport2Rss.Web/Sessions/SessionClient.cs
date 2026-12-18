using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace Beatport2Rss.Web.Sessions;

internal sealed class SessionClient(HttpClient httpClient, IConfiguration? configuration = null)
{
    public async Task<SessionResult> CreateAsync(string emailAddress, string password, bool rememberMe, CancellationToken cancellationToken)
    {
        var result = await SendAsync(HttpMethod.Post, "sessions", new { emailAddress, password, rememberMe }, null, cancellationToken);
        if (result.Tokens is { } tokens &&
            (rememberMe ? tokens.PersistentSession is not { IdleTimeoutInDays: > 0 } : tokens.PersistentSession is not null))
        {
            return SessionResult.Unavailable;
        }

        return result;
    }

    public Task<SessionResult> RefreshAsync(
        string accessToken,
        string refreshToken,
        string rotationId,
        CancellationToken cancellationToken) =>
        SendAsync(HttpMethod.Put, "sessions/current", new { refreshToken, rotationId }, accessToken, cancellationToken);

    public Task<SessionResult> DeleteAsync(string accessToken, CancellationToken cancellationToken) =>
        SendAsync(HttpMethod.Delete, "sessions/current", null, accessToken, cancellationToken);

    public Task<SessionResult> GetCurrentAsync(string accessToken, CancellationToken cancellationToken) =>
        SendAsync(HttpMethod.Get, "sessions/current", null, accessToken, cancellationToken);

    public Task<SessionResult> RecordActivityAsync(string accessToken, CancellationToken cancellationToken) =>
        SendAsync(HttpMethod.Put, "sessions/current/activity", null, accessToken, cancellationToken);

    private async Task<SessionResult> SendAsync(
        HttpMethod method,
        string path,
        object? body,
        string? accessToken,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Add("Api-Version", "1.0");
        if (path == "sessions/current/activity" && configuration?["WebSessionActivityKey"] is { Length: > 0 } key)
        {
            request.Headers.Add("X-Web-Session-Activity-Key", key);
        }

        if (accessToken is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        }

        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        try
        {
            using var response = await httpClient.SendAsync(request, cancellationToken);
            if (path == "sessions/current/activity" && response.StatusCode == HttpStatusCode.Forbidden)
            {
                return SessionResult.Unavailable;
            }

            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.BadRequest)
            {
                return SessionResult.Rejected;
            }

            if (method == HttpMethod.Get && response.StatusCode == HttpStatusCode.OK)
            {
                var current = await response.Content.ReadFromJsonAsync<CurrentSession>(cancellationToken);
                return current?.IsExpired switch
                {
                    true => SessionResult.Rejected,
                    false => SessionResult.Success,
                    null => SessionResult.Unavailable,
                };
            }

            if (method == HttpMethod.Delete || path == "sessions/current/activity")
            {
                var succeeded = response.IsSuccessStatusCode || (response.StatusCode == HttpStatusCode.NotFound && method == HttpMethod.Delete);
                return succeeded ? SessionResult.Success : SessionResult.Unavailable;
            }

            if ((method == HttpMethod.Post && response.StatusCode == HttpStatusCode.Created)
                || (method == HttpMethod.Put && response.StatusCode == HttpStatusCode.OK))
            {
                var tokens = await response.Content.ReadFromJsonAsync<SessionTokens>(cancellationToken);
                if (tokens is { ExpiresIn: > 0 } && !string.IsNullOrWhiteSpace(tokens.AccessToken)
                    && !string.IsNullOrWhiteSpace(tokens.RefreshToken))
                {
                    return new SessionResult(tokens);
                }
            }
        }
        catch (HttpRequestException)
        {
            return SessionResult.Unavailable;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return SessionResult.Unavailable;
        }
        catch (JsonException)
        {
            return SessionResult.Unavailable;
        }

        return SessionResult.Unavailable;
    }

    private sealed record CurrentSession(bool? IsExpired);
}

internal sealed record SessionTokens(string AccessToken, string RefreshToken, int ExpiresIn, PersistentSessionPolicy? PersistentSession = null);

internal sealed record PersistentSessionPolicy(int IdleTimeoutInDays, DateTimeOffset AbsoluteExpiresAt);

internal sealed record SessionResult(SessionTokens? Tokens, bool IsRejected = false, bool IsUnavailable = false)
{
    public static SessionResult Success { get; } = new(Tokens: null);
    public static SessionResult Rejected { get; } = new(null, IsRejected: true);
    public static SessionResult Unavailable { get; } = new(null, IsUnavailable: true);
}
