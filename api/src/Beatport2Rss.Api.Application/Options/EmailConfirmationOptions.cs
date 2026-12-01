using Beatport2Rss.Common.Options.Interfaces;

namespace Beatport2Rss.Api.Application.Options;

public sealed record EmailConfirmationOptions :
    IBeatport2RssOptions<EmailConfirmationOptions>
{
    private const int MaxLifetimeInHours = 24 * 7;
    private const int MinLifetimeInHours = 24 * 1;

    public required bool IsEnabled { get; init; }

    public required int LifetimeInHours { get; init; }

    public required string From { get; init; }

    public required Uri ConfirmationEmailUri { get; init; }

    public static bool Validate(EmailConfirmationOptions options) =>
        options.LifetimeInHours is >= MinLifetimeInHours and <= MaxLifetimeInHours &&
        !string.IsNullOrWhiteSpace(options.From) &&
        options.ConfirmationEmailUri is { IsAbsoluteUri: true } uri &&
        (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps) &&
        string.IsNullOrEmpty(uri.Query) &&
        string.IsNullOrEmpty(uri.Fragment) &&
        string.IsNullOrEmpty(uri.UserInfo);
}