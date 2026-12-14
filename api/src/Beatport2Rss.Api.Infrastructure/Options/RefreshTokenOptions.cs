using Beatport2Rss.Common.Options.Interfaces;

namespace Beatport2Rss.Api.Infrastructure.Options;

public sealed record RefreshTokenOptions :
    IBeatport2RssOptions<RefreshTokenOptions>
{
    public const int RotationKeyMinLength = 32;

    public static bool ValidateOnStart => true;

    public static IEnumerable<(Func<RefreshTokenOptions, bool> Validate, string Reason)> Validations =>
    [
        (
            options => !string.IsNullOrWhiteSpace(options.RotationKey) && options.RotationKey.Length >= RotationKeyMinLength,
            $"rotation key must contain at least {RotationKeyMinLength} characters"
        ),
    ];

    public required string RotationKey { get; init; }

    public required int ExpiresIn { get; init; }
}
