using Beatport2Rss.Common.Options.Interfaces;

namespace Beatport2Rss.Builder.Infrastructure.Options;

internal sealed record RssFeedOptions :
    IBeatport2RssOptions<RssFeedOptions>
{
    public required Uri Website { get; init; }

    public static bool Validate(RssFeedOptions options) =>
        options.Website is { IsAbsoluteUri: true } uri &&
        (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
}