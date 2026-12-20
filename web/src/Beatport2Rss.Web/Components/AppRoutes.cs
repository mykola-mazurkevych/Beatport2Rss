using Microsoft.AspNetCore.Components;

namespace Beatport2Rss.Web.Components;

internal static class AppRoutes
{
    public const string Index = "/app";
    public const string MyFeeds = Index + "/feeds";
    public const string FeedManagement = MyFeeds + "/manage/";
    public const string FeedDetails = FeedManagement + "{Slug}";
    public const string PublicFeeds = MyFeeds + "/public";
    public const string Tags = Index + "/tags";
    public const string Subscriptions = Index + "/subscriptions";
    public const string Plan = Index + "/plan";
    public const string Settings = Index + "/settings";

    private static readonly Dictionary<string, string> PageTitles = new(StringComparer.OrdinalIgnoreCase)
    {
        [MyFeeds] = "MyFeeds",
        [PublicFeeds] = "PublicFeeds",
        [Tags] = "Tags",
        [Subscriptions] = "Subscriptions",
        [Plan] = "MyPlan",
        [Settings] = "Settings",
    };

    public static string FeedDetailsPath(string slug) => FeedManagement + Uri.EscapeDataString(slug);

    public static string CurrentPath(NavigationManager navigation) =>
        navigation.ToAbsoluteUri(navigation.Uri).AbsolutePath.TrimEnd('/');

    public static string TitleKey(string path) => PageTitles[path];
}
