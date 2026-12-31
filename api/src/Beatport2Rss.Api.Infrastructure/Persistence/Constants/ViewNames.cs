namespace Beatport2Rss.Api.Infrastructure.Persistence.Constants;

internal static class ViewNames
{
    public const string EmailConfirmations = ViewPrefix + nameof(EmailConfirmations);
    public const string Feeds = ViewPrefix + nameof(Feeds);
    public const string FeedSubscriptions = ViewPrefix + nameof(FeedSubscriptions);
    public const string Sessions = ViewPrefix + nameof(Sessions);
    public const string Subscriptions = ViewPrefix + nameof(Subscriptions);
    public const string SubscriptionTags = ViewPrefix + nameof(SubscriptionTags);
    public const string Tags = ViewPrefix + nameof(Tags);
    public const string UserPlans = ViewPrefix + nameof(UserPlans);
    public const string Users = ViewPrefix + nameof(Users);

    private const string ViewPrefix = "vw";
}
