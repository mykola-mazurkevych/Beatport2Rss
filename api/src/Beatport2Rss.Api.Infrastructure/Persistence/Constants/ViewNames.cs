namespace Beatport2Rss.Api.Infrastructure.Persistence.Constants;

internal static class ViewNames
{
    private const string ViewPrefix = "vw";

    public const string EmailConfirmations = ViewPrefix + nameof(EmailConfirmations);
    public const string Feeds = ViewPrefix + nameof(Feeds);
    public const string Sessions = ViewPrefix + nameof(Sessions);
    public const string Subscriptions = ViewPrefix + nameof(Subscriptions);
    public const string SubscriptionTags = ViewPrefix + nameof(SubscriptionTags);
    public const string Tags = ViewPrefix + nameof(Tags);
    public const string Users = ViewPrefix + nameof(Users);
    public const string UserPlans = ViewPrefix + nameof(UserPlans);
}