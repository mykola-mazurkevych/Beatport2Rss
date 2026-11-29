using Beatport2Rss.Common.Options.Interfaces;

namespace Beatport2Rss.Api.Application.Options;

public sealed record EmailConfirmationOptions :
    IBeatport2RssOptions<EmailConfirmationOptions>
{
    private const int MaxLifetimeInHours = 24 * 7;
    private const int MinLifetimeInHours = 24 * 1;

    public required bool IsEnabled { get; init; }

    public required int LifetimeInHours { get; init; }

    public required string TemplateName { get; init; }

    public static bool Validate(EmailConfirmationOptions options) =>
        options.LifetimeInHours is >= MinLifetimeInHours and <= MaxLifetimeInHours &&
        !string.IsNullOrWhiteSpace(options.TemplateName);
}