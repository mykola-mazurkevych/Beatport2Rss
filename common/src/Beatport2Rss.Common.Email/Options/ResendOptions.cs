using Beatport2Rss.Common.Options.Interfaces;

namespace Beatport2Rss.Common.Email.Options;

internal sealed record ResendOptions :
    IBeatport2RssOptions<ResendOptions>
{
    public required string ApiToken { get; init; }

    public static bool Validate(ResendOptions options) =>
        !string.IsNullOrWhiteSpace(options.ApiToken);
}