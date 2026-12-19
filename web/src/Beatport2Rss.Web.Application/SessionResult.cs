namespace Beatport2Rss.Web.Application;

public sealed record SessionResult(SessionTokens? Tokens, bool IsRejected = false, bool IsUnavailable = false)
{
    public static SessionResult Success { get; } = new(Tokens: null);
    public static SessionResult Rejected { get; } = new(null, IsRejected: true);
    public static SessionResult Unavailable { get; } = new(null, IsUnavailable: true);
}
