using Microsoft.AspNetCore.Components;

namespace Beatport2Rss.Web.Components;

internal static class AppRoutes
{
    public const string Index = "/app";
    public const string MyFeeds = Index + "/feeds";
    public const string PublicFeeds = MyFeeds + "/public";
    public const string Tags = Index + "/tags";
    public const string Subscriptions = Index + "/subscriptions";
    public const string Plan = Index + "/plan";
    public const string Settings = Index + "/settings";

    private static readonly string[] Pages = [MyFeeds, PublicFeeds, Tags, Subscriptions, Plan, Settings];

    public static string? CurrentPage(NavigationManager navigation)
    {
        var path = navigation.ToAbsoluteUri(navigation.Uri).AbsolutePath.TrimEnd('/');
        return Array.Find(Pages, page => string.Equals(page, path, StringComparison.OrdinalIgnoreCase));
    }
}
