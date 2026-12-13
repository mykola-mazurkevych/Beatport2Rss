using Beatport2Rss.Common.Options.Interfaces;

namespace Beatport2Rss.Api.Infrastructure.Options;

public sealed record RefreshTokenOptions :
    IBeatport2RssOptions<RefreshTokenOptions>
{
    public static bool ValidateOnStart => true;

    public static IEnumerable<(Func<RefreshTokenOptions, bool> validate, string reason)> Validations =>
    [
        (
            options => !string.IsNullOrWhiteSpace(options.RotationKey) && options.RotationKey.Length >= 32,
            "RotationKey must contain at least 32 characters"
        )
    ];

    public required string RotationKey { get; init; }

    public required int ExpiresIn { get; init; }
}