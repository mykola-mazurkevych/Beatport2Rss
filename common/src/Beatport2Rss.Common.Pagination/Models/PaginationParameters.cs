namespace Beatport2Rss.Common.Pagination.Models;

public abstract record PaginationParameters
{
    private const int DefaultSize = 20;
    private const int MaxSize = 100;
    private const int MinSize = 1;

    protected PaginationParameters(int? size) =>
        Size = Math.Clamp(size ?? DefaultSize, MinSize, MaxSize);

    public int Size { get; }
}
