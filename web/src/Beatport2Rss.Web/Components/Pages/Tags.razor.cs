using System.Net;
using System.Security.Claims;
using System.Text.Json;

using Beatport2Rss.Web.Tags;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;

namespace Beatport2Rss.Web.Components.Pages;

#pragma warning disable CA1515 // Razor generates a public component declaration.
public sealed partial class Tags
{
    private readonly CancellationTokenSource _lifetime = new();
    private CancellationTokenSource? _load;
    private TagPage? _page;
    private TagRow? _deleteTag;
    private string _search = string.Empty;
    private string _name = string.Empty;
    private string? _editingSlug;
    private string? _direction;
    private string? _cursor;
    private string? _loadError;
    private string? _actionError;
    private bool _loading = true;
    private bool _saving;

    [CascadingParameter]
    private Task<AuthenticationState> Authentication { get; set; } = null!;

    public async ValueTask DisposeAsync()
    {
        await _lifetime.CancelAsync();
        _lifetime.Dispose();
        _load?.Dispose();
    }

    protected override Task OnInitializedAsync() =>
        RendererInfo.IsInteractive ? LoadAsync() : Task.CompletedTask;

    private Task SearchAsync() => LoadAsync(debounce: true);

    private async Task LoadAsync(string? direction = null, string? cursor = null, bool debounce = false, bool afterSave = false)
    {
        var previousLoad = _load;
        using var load = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        _load = load;
        _direction = direction;
        _cursor = cursor;
        _loadError = null;
        _loading = true;
        var search = _search;

        try
        {
            if (previousLoad is not null)
            {
                await previousLoad.CancelAsync();
            }

            if (debounce)
            {
                await Task.Delay(300, load.Token);
            }

            var user = (await Authentication).User;
            var page = await Client.ListAsync(user, search, direction, cursor, load.Token);
            if (!load.IsCancellationRequested)
            {
                _page = page;
            }
        }
        catch (OperationCanceledException) when (load.IsCancellationRequested)
        {
        }
        catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.Unauthorized)
        {
            if (!load.IsCancellationRequested)
            {
                _loadError = "TagSessionError";
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or OperationCanceledException
            or StackExchange.Redis.RedisException)
        {
            if (!load.IsCancellationRequested)
            {
                _loadError = afterSave ? "TagSavedReloadError" : "TagLoadError";
            }
        }
        finally
        {
            if (ReferenceEquals(_load, load))
            {
                _load = null;
                _loading = false;
            }
        }
    }

    private void Edit(TagRow tag)
    {
        _actionError = null;
        _editingSlug = tag.Slug;
        _name = tag.Name;
    }

    private void ResetForm()
    {
        _editingSlug = null;
        _name = string.Empty;
        _actionError = null;
    }

    private Task SaveAsync()
    {
        if (_saving || _deleteTag is not null)
        {
            return Task.CompletedTask;
        }

        var name = _name.Trim();
        if (name.Length == 0)
        {
            _actionError = "TagInvalidName";
            return Task.CompletedTask;
        }

        var slug = _editingSlug;
        return MutateAsync((user, token) => Client.SaveAsync(user, slug, name, token),
            slug is null ? HttpStatusCode.Created : HttpStatusCode.Found);
    }

    private Task DeleteAsync() =>
        _saving || _deleteTag is not { } tag
            ? Task.CompletedTask
            : MutateAsync((user, token) => Client.DeleteAsync(user, tag.Slug, token), HttpStatusCode.NoContent);

    private async Task MutateAsync(
        Func<ClaimsPrincipal, CancellationToken, Task<HttpStatusCode>> action,
        HttpStatusCode expectedStatus)
    {
        _saving = true;
        _actionError = null;
        var cancellationToken = _lifetime.Token;
        try
        {
            var user = (await Authentication).User;
            var status = await action(user, cancellationToken);
            if (status != expectedStatus)
            {
                _actionError = status switch
                {
                    HttpStatusCode.BadRequest => "TagInvalidName",
                    HttpStatusCode.Conflict => "TagConflict",
                    HttpStatusCode.NotFound => "TagMissing",
                    HttpStatusCode.Unauthorized => "TagSessionError",
                    HttpStatusCode.Forbidden => "TagForbidden",
                    _ => "TagSaveError",
                };
                return;
            }

            _deleteTag = null;
            ResetForm();
            if (!cancellationToken.IsCancellationRequested)
            {
                await LoadAsync(afterSave: true);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.Unauthorized)
        {
            _actionError = "TagSessionError";
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or StackExchange.Redis.RedisException)
        {
            _actionError = "TagSaveError";
        }
        finally
        {
            _saving = false;
        }
    }
}
