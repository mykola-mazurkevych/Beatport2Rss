using Beatport2Rss.Common.Options.Interfaces;

namespace Beatport2Rss.Common.Email.Resend.Options;

internal sealed record ResendOptions :
    IBeatport2RssOptions<ResendOptions>
{
    public static bool ValidateOnStart => true;

    public static IEnumerable<(Func<ResendOptions, bool> Validate, string Reason)> Validations =>
    [
        (
            options => !string.IsNullOrWhiteSpace(options.ApiToken),
            "API token should not be empty"
        ),
    ];

    public required string ApiToken { get; init; }
}
