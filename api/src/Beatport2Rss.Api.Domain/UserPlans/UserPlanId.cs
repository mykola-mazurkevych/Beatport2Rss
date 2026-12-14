using Beatport2Rss.Common.Domain.Exceptions;
using Beatport2Rss.Common.Domain.Interfaces;

using Light.GuardClauses;

namespace Beatport2Rss.Api.Domain.UserPlans;

public readonly record struct UserPlanId :
    IId<UserPlanId>
{
    private UserPlanId(Guid value) => Value = value;

    public Guid Value { get; }

    public static bool operator <(UserPlanId left, UserPlanId right) => left.Value < right.Value;
    public static bool operator >(UserPlanId left, UserPlanId right) => left.Value > right.Value;
    public static bool operator <=(UserPlanId left, UserPlanId right) => left.Value <= right.Value;
    public static bool operator >=(UserPlanId left, UserPlanId right) => left.Value >= right.Value;

    public static UserPlanId Create(Guid value) =>
        new(value.MustNotBeEmpty(() => new InvalidValueObjectValueException($"{nameof(UserPlanId)} cannot be empty")));

    public int CompareTo(UserPlanId other) => Value.CompareTo(other.Value);
    public bool Equals(UserPlanId other) => Value == other.Value;
    public override int GetHashCode() => Value.GetHashCode();
    public override string ToString() => Value.ToString();
}
