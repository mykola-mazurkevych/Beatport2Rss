namespace Beatport2Rss.Web.Application;

public sealed record SessionRefreshRequest(string AccessToken, string RefreshToken, string RotationId);
