using Beatport2Rss.Api.Domain.Countries;
using Beatport2Rss.Api.Domain.UserPlans;
using Beatport2Rss.Common.Domain.Common;
using Beatport2Rss.Common.Domain.Constants;
using Beatport2Rss.Common.Domain.Interfaces;
using Beatport2Rss.Common.Domain.Users;

namespace Beatport2Rss.Api.Domain.Users;

public sealed class User :
    IAggregateRoot<UserId>
{
    public const int NameLength = MaxLengthConstants.Name;

    private User()
    {
    }

    public UserId Id { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public EmailAddress EmailAddress { get; private set; }
    public PasswordHash PasswordHash { get; private set; }

    public string? FirstName { get; private set; }
    public string? LastName { get; private set; }

    public UserStatus Status { get; private set; }

    public CountryCode? CountryCode { get; private set; }

    public UserPlanId UserPlanId { get; private set; }

    public bool IsActive =>
        Status == UserStatus.Active;

    public static User Create(
        UserId id,
        DateTimeOffset createdAt,
        EmailAddress emailAddress,
        PasswordHash passwordHash,
        string? firstName,
        string? lastName,
        UserStatus status,
        CountryCode? countryCode,
        UserPlanId userPlanId) =>
        new()
        {
            Id = id,
            CreatedAt = createdAt,
            EmailAddress = emailAddress,
            PasswordHash = passwordHash,
            FirstName = firstName,
            LastName = lastName,
            Status = status,
            CountryCode = countryCode,
            UserPlanId = userPlanId,
        };

    public void UpdateEmailAddress(EmailAddress emailAddress) =>
        EmailAddress = emailAddress;

    public void UpdatePasswordHash(PasswordHash passwordHash) =>
        PasswordHash = passwordHash;

    public void UpdateFirstName(string? firstName) =>
        FirstName = firstName;

    public void UpdateLastName(string? lastName) =>
        LastName = lastName;

    public void UpdateStatus(bool isActive) =>
        Status = isActive ? UserStatus.Active : UserStatus.Inactive;

    public void UpdateCountry(CountryCode? countryCode) =>
        CountryCode = countryCode;

    public void UpdatePlan(UserPlanId userPlanId) =>
        UserPlanId = userPlanId;
}