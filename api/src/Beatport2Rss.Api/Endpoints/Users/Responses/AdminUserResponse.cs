using Beatport2Rss.Api.Application.ReadModels.Users;
using Beatport2Rss.Api.Domain.Users;

namespace Beatport2Rss.Api.Endpoints.Users.Responses;

internal sealed record AdminUserResponse(
    Guid Id, string EmailAddress, string? FirstName, string? LastName,
    UserStatus Status, Guid UserPlanId, DateTimeOffset CreatedAt)
{
    public static AdminUserResponse Create(UserPaginableReadModel user) =>
        new(user.Id.Value, user.EmailAddress.Value, user.FirstName, user.LastName,
            user.Status, user.UserPlanId.Value, user.CreatedAt);
}
