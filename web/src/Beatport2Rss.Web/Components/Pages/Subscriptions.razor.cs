using System.Net;
using System.Text.Json;

using Beatport2Rss.Web.Subscriptions;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;

namespace Beatport2Rss.Web.Components.Pages;

#pragma warning disable CA1515 // Razor generates a public component declaration.
public sealed partial class Subscriptions
{
    private readonly CancellationTokenSource _lifetime = new();
    private string _name = string.Empty;
    private string _type = "artist";
    private SubscriptionSearch? _search;
    private SubscriptionPage? _page;
    private SubscriptionSearch? _retrySearch;
    private SubscriptionCursor? _retryCursor;
    private SubscriptionHit? _requested;
    private string? _searchError;
    private string? _requestError;
    private bool _busy;
    private bool _loading;

    [CascadingParameter]
    private Task<AuthenticationState> Authentication { get; set; } = null!;

    public async ValueTask DisposeAsync()
    {
        await _lifetime.CancelAsync();
        _lifetime.Dispose();
    }

    private static bool IsOperationError(Exception error) =>
        error is HttpRequestException or JsonException or OperationCanceledException or StackExchange.Redis.RedisException;

    private static string ErrorKey(Exception error, string fallback) =>
        (error as HttpRequestException)?.StatusCode == HttpStatusCode.Unauthorized ? "SessionUnavailable" : fallback;

    private Task SearchAsync()
    {
        if (_busy)
        {
            return Task.CompletedTask;
        }

        var name = _name.Trim();
        if (name.Length != 0)
        {
            return LoadAsync(new SubscriptionSearch(name, _type), null);
        }

        _searchError = "SubscriptionSearchRequired";
        _retrySearch = null;
        return Task.CompletedTask;
    }

    private Task NavigateAsync(SubscriptionPage page, SubscriptionSearch search, SubscriptionCursor? cursor) =>
        ReferenceEquals(_page, page) && cursor is not null ? LoadAsync(search, cursor) : Task.CompletedTask;

    private async Task LoadAsync(SubscriptionSearch search, SubscriptionCursor? cursor)
    {
        if (_busy)
        {
            return;
        }

        _busy = _loading = true;
        _page = null;
        _searchError = _requestError = null;
        _requested = null;
        _retrySearch = search;
        _retryCursor = cursor;
        var token = _lifetime.Token;
        try
        {
            _page = await Client.SearchAsync((await Authentication).User, search, cursor, token);
            _search = search;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
        }
        catch (HttpRequestException error) when (error.StatusCode == HttpStatusCode.BadRequest && cursor is not null)
        {
            _retryCursor = null;
            _searchError = "SubscriptionCursorExpired";
        }
        catch (Exception error) when (IsOperationError(error))
        {
            _searchError = ErrorKey(error, "SubscriptionSearchError");
        }
        finally
        {
            _busy = _loading = false;
        }
    }

    private async Task RequestAsync(SubscriptionPage page, SubscriptionHit hit)
    {
        if (_busy || !ReferenceEquals(_page, page))
        {
            return;
        }

        _busy = true;
        _requestError = null;
        _requested = null;
        var token = _lifetime.Token;
        try
        {
            await Client.RequestAsync((await Authentication).User, hit, token);
            _requested = hit;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
        }
        catch (Exception error) when (IsOperationError(error))
        {
            _requestError = ErrorKey(error, "SubscriptionRequestError");
        }
        finally
        {
            _busy = false;
        }
    }
}
