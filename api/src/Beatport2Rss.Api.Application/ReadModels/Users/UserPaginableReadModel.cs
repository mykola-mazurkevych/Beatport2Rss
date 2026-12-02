using Beatport2Rss.Api.Domain.UserPlans;
using Beatport2Rss.Api.Domain.Users;
using Beatport2Rss.Common.Domain.Common;
using Beatport2Rss.Common.Domain.Users;
using Beatport2Rss.Common.SharedKernel.Interfaces;

namespace Beatport2Rss.Api.Application.ReadModels.Users;

public sealed record UserPaginableReadModel : IPaginable<UserId>
{
    public required UserId Id { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }
    public required EmailAddress EmailAddress { get; init; }
    public required string? FirstName { get; init; }
    public required string? LastName { get; init; }
    public required UserStatus Status { get; init; }
    public required UserPlanId UserPlanId { get; init; }
}
