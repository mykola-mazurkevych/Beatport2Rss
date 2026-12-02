using System.Security.Cryptography;
using Microsoft.Extensions.Caching.Memory;

namespace Beatport2Rss.Web.Administration;

internal sealed class AdminSessionStore : IDisposable
{
    public const string CookieName = "beatport-admin-session";
    private readonly MemoryCache _cache = new(new MemoryCacheOptions { SizeLimit = 1000 });

    public string Create(string token, int expiresIn)
    {
        var id = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        _cache.Set(id, token, new MemoryCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(Math.Min(expiresIn, 8 * 60 * 60)),
            Size = 1
        });
        return id;
    }

    public string? Get(HttpContext context)
    {
        var id = context.Request.Cookies[CookieName];
        return id is { Length: 64 } && _cache.TryGetValue(id, out string? token) ? token : null;
    }

    public void Remove(HttpContext context)
    {
        if (context.Request.Cookies.TryGetValue(CookieName, out var id))
        {
            _cache.Remove(id);
        }
    }

    public void Dispose() => _cache.Dispose();
}
