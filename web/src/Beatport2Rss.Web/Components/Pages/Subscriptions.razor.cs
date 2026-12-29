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
    private string _type = "Artist";
    private SubscriptionSearch? _search;
    private SubscriptionPage? _page;
    private SubscriptionSearch? _retrySearch;
    private int _retryPageNumber;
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
            return LoadAsync(new SubscriptionSearch(name, _type), pageNumber: 1);
        }

        _searchError = "SubscriptionSearchRequired";
        _retrySearch = null;
        return Task.CompletedTask;
    }

    private Task NavigateAsync(SubscriptionPage page, SubscriptionSearch search, int? pageNumber) =>
        ReferenceEquals(_page, page) && pageNumber is { } targetPage ? LoadAsync(search, targetPage) : Task.CompletedTask;

    private async Task LoadAsync(SubscriptionSearch search, int pageNumber)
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
        _retryPageNumber = pageNumber;
        var token = _lifetime.Token;
        try
        {
            _page = await Client.SearchAsync((await Authentication).User, search, pageNumber, token);
            _search = search;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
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
