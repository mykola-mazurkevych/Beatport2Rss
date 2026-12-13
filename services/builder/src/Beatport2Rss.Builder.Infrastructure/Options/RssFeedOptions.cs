using Beatport2Rss.Common.Options.Interfaces;

namespace Beatport2Rss.Builder.Infrastructure.Options;

internal sealed record RssFeedOptions :
    IBeatport2RssOptions<RssFeedOptions>
{
    public static bool ValidateOnStart => true;

    public static IEnumerable<(Func<RssFeedOptions, bool> validate, string failureMessage)> Validations =>
    [
        (
            options =>
                options.Website is { IsAbsoluteUri: true } uri &&
                (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps),
            "website is not valid"
        )
    ];

    public required Uri Website { get; init; }
}