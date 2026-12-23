using Beatport2Rss.Common.Domain.Interfaces;
using Beatport2Rss.Common.Pagination.Models;

namespace Beatport2Rss.Common.Pagination.Interfaces;

public interface ICursorEncoder
{
    string Encode<TId>(Cursor<TId> cursor)
        where TId : struct, IId<TId>;

    Cursor<TId>? Decode<TId>(string? base64String)
        where TId : struct, IId<TId>;

    bool TryDecode<TId>(string? base64String, out Cursor<TId>? cursor)
        where TId : struct, IId<TId>;
}
