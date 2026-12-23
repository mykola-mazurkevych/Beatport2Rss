using Beatport2Rss.Common.Domain.Interfaces;

namespace Beatport2Rss.Common.Pagination.EntityFrameworkCore;

public sealed record Cursor<TId>(
    DateTimeOffset CreatedAt,
    TId Id)
    where TId : struct, IId<TId>;
