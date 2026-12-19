using System.Globalization;

using Microsoft.AspNetCore.Authentication;

namespace Beatport2Rss.Web.Application;

public static class SessionTicketProperties
{
    private const string AccessToken = "access_token";
    private const string RefreshToken = "refresh_token";
    private const string RotationId = "rotation_id";
    private const string RefreshAfter = "refresh_after";

    public static string? GetAccessToken(AuthenticationProperties properties) => properties.GetString(AccessToken);

    public static string? GetRefreshToken(AuthenticationProperties properties) => properties.GetString(RefreshToken);

    public static SessionRefreshRequest GetRefreshRequest(AuthenticationProperties properties) =>
        new(properties.Items[AccessToken]!, properties.Items[RefreshToken]!, properties.Items[RotationId]!);

    public static bool HasValidRotationId(AuthenticationProperties properties) =>
        Guid.TryParseExact(properties.GetString(RotationId), "D", out var rotationId) && rotationId != Guid.Empty;

    internal static long GetRefreshAfter(AuthenticationProperties properties) =>
        long.Parse(properties.Items[RefreshAfter]!, CultureInfo.InvariantCulture);

    internal static void SetTokens(AuthenticationProperties properties, SessionTokens tokens, DateTimeOffset refreshAfter)
    {
        properties.Items[AccessToken] = tokens.AccessToken;
        properties.Items[RefreshToken] = tokens.RefreshToken;
        properties.Items[RotationId] = Guid.NewGuid().ToString("D");
        properties.Items[RefreshAfter] = refreshAfter.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
    }
}
