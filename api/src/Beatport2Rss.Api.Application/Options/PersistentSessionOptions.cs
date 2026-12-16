using Beatport2Rss.Common.Options.Interfaces;

namespace Beatport2Rss.Api.Application.Options;

public sealed record PersistentSessionOptions :
  IBeatport2RssOptions<PersistentSessionOptions>
{
    public static bool ValidateOnStart => true;

    public static IEnumerable<(Func<PersistentSessionOptions, bool> Validate, string Reason)> Validations =>
    [
        (
            options => options.IdleTimeoutInDays > 0,
            "idle timeout in days must be positive"
        ),
        (
            options => options.AbsoluteLifetimeInDays > 0,
            "absolute lifetime in days must be positive"
        ),
    ];

    public required int IdleTimeoutInDays { get; init; }
    public required int AbsoluteLifetimeInDays { get; init; }
}
