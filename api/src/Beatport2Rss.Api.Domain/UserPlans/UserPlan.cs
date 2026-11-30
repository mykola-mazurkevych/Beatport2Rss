using Beatport2Rss.Common.Domain.Constants;
using Beatport2Rss.Common.Domain.Interfaces;

namespace Beatport2Rss.Api.Domain.UserPlans;

public sealed class UserPlan :
    IAggregateRoot<UserPlanId>
{
    public const int NameLength = MaxLengthConstants.Name;

    private UserPlan()
    {
    }

    public UserPlanId Id { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public string Name { get; private set; } = null!;

    public int? MaxFeedsPerUser { get; private set; }

    public int? MaxSubscriptionsPerFeed { get; private set; }

    public bool IsHidden { get; private set; }

    public static UserPlan Create(
        UserPlanId id,
        DateTimeOffset createdAt,
        string name,
        int? maxFeedsPerUser,
        int? maxSubscriptionsPerFeed,
        bool isHidden) =>
        new()
        {
            Id = id,
            CreatedAt = createdAt,
            Name = name,
            MaxFeedsPerUser = maxFeedsPerUser,
            MaxSubscriptionsPerFeed = maxSubscriptionsPerFeed,
            IsHidden = isHidden,
        };
}