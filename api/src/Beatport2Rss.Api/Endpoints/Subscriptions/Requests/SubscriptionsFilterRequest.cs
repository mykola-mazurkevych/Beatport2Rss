using Beatport2Rss.Common.Domain.Subscriptions;

namespace Beatport2Rss.Api.Endpoints.Subscriptions.Requests;

internal readonly record struct SubscriptionsFilterRequest(SubscriptionType Value)
{
    public static bool TryParse(string? value, out SubscriptionsFilterRequest filter)
    {
        if (string.Equals(value, nameof(SubscriptionType.Artist), StringComparison.OrdinalIgnoreCase))
        {
            filter = new SubscriptionsFilterRequest(SubscriptionType.Artist);
            return true;
        }

        if (string.Equals(value, nameof(SubscriptionType.Label), StringComparison.OrdinalIgnoreCase))
        {
            filter = new SubscriptionsFilterRequest(SubscriptionType.Label);
            return true;
        }

        filter = default;
        return false;
    }
}
