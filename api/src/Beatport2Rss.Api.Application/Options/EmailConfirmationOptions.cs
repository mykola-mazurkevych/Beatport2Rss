using Beatport2Rss.Common.Options.Interfaces;

namespace Beatport2Rss.Api.Application.Options;

public sealed record EmailConfirmationOptions :
    IBeatport2RssOptions<EmailConfirmationOptions>
{
    private const int MaxLifetimeInHours = 24 * 7;
    private const int MinLifetimeInHours = 24 * 1;

    public static bool ValidateOnStart => true;

    public static IEnumerable<(Func<EmailConfirmationOptions, bool> validate, string failureMessage)> Validations =>
    [
        (
            options => options.LifetimeInHours is >= MinLifetimeInHours and <= MaxLifetimeInHours,
            $"lifetime in hours should be between {MinLifetimeInHours} and {MaxLifetimeInHours}"
        ),
        (
            options => !string.IsNullOrWhiteSpace(options.From),
            "from should not be empty"
        ),
        (
            options =>
                options.Uri is { IsAbsoluteUri: true } uri &&
                (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps) &&
                string.IsNullOrEmpty(uri.Query) &&
                string.IsNullOrEmpty(uri.Fragment) &&
                string.IsNullOrEmpty(uri.UserInfo),
            "uri should be valid"
        )
    ];

    public required bool IsEnabled { get; init; }

    public required int LifetimeInHours { get; init; }

    public required string From { get; init; }

    public required Uri Uri { get; init; }
}