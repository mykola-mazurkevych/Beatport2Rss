using Beatport2Rss.Common.Miscellaneous.Interfaces;

namespace Beatport2Rss.Web.Sessions;

internal sealed class SessionTimeProvider(IClock clock) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => clock.UtcNow;
}
