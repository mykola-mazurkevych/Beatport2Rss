namespace Beatport2Rss.Web.Application;

public sealed record SessionTokens(string AccessToken, string RefreshToken, int ExpiresIn);
