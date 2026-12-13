using Beatport2Rss.Common.Options.Interfaces;

namespace Beatport2Rss.Common.Email.Options;

internal sealed record ResendOptions :
    IBeatport2RssOptions<ResendOptions>
{
    public static bool ValidateOnStart => true;

    public static IEnumerable<(Func<ResendOptions, bool> validate, string failureMessage)> Validations =>
    [
        (
            options => !string.IsNullOrWhiteSpace(options.ApiToken),
            "API token should not be empty"
        )
    ];

    public required string ApiToken { get; init; }
}