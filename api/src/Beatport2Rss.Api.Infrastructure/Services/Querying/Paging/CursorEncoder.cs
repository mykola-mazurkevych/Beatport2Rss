#pragma warning disable CA1031 // Do not catch general exception types

using System.Text.Json;

using Beatport2Rss.Api.Application.Interfaces.Querying.Paging;
using Beatport2Rss.Api.Application.Querying.Paging;
using Beatport2Rss.Common.Domain.Interfaces;

using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace Beatport2Rss.Api.Infrastructure.Services.Querying.Paging;

internal sealed class CursorEncoder(
    IOptions<JsonSerializerOptions> options) :
    ICursorEncoder
{
    private readonly JsonSerializerOptions _options = options.Value;

    public string Encode<TId>(Cursor<TId> cursor)
        where TId : struct, IId<TId>
    {
        var json = JsonSerializer.Serialize(cursor, _options);
        var bytes = System.Text.Encoding.UTF8.GetBytes(json);
        return Base64UrlTextEncoder.Encode(bytes);
    }

    public Cursor<TId>? Decode<TId>(string? base64String)
        where TId : struct, IId<TId>
    {
        if (string.IsNullOrEmpty(base64String))
        {
            return null;
        }

        var bytes = Base64UrlTextEncoder.Decode(base64String);
        var json = System.Text.Encoding.UTF8.GetString(bytes);
        return JsonSerializer.Deserialize<Cursor<TId>>(json, _options);
    }

    public bool TryDecode<TId>(string? base64String, out Cursor<TId>? cursor)
        where TId : struct, IId<TId>
    {
        cursor = null;

        try
        {
            cursor = Decode<TId>(base64String);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }
}
