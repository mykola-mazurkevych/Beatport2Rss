namespace Beatport2Rss.Api.Domain.UserPlans;

public static class UserPlanIds
{
    public static readonly UserPlanId Demo =
        UserPlanId.Create(Guid.Parse("019ad8de-73e0-7000-8000-000000000001"));

    public static readonly UserPlanId HiddenUnlimited =
        UserPlanId.Create(Guid.Parse("019ad8de-73e0-7000-8000-000000000002"));
}
