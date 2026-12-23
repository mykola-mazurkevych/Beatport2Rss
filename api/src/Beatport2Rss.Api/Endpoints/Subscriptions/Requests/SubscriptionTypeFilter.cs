using Beatport2Rss.Common.Domain.Subscriptions;

namespace Beatport2Rss.Api.Endpoints.Subscriptions.Requests;

internal readonly record struct SubscriptionTypeFilter(SubscriptionType Value)
{
    public static bool TryParse(string? value, out SubscriptionTypeFilter filter)
    {
        if (string.Equals(value, nameof(SubscriptionType.Artist), StringComparison.OrdinalIgnoreCase))
        {
            filter = new SubscriptionTypeFilter(SubscriptionType.Artist);
            return true;
        }

        if (string.Equals(value, nameof(SubscriptionType.Label), StringComparison.OrdinalIgnoreCase))
        {
            filter = new SubscriptionTypeFilter(SubscriptionType.Label);
            return true;
        }

        filter = default;
        return false;
    }
}
