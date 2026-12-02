using Beatport2Rss.Api.Application.ReadModels.Users;
using Beatport2Rss.Common.Domain.Common;
using Beatport2Rss.Common.Domain.Users;

namespace Beatport2Rss.Api.Application.Interfaces.Persistence.Repositories;

public interface IUserQueryRepository
{
    IQueryable<UserPaginableReadModel> GetUsersAsQueryable(EmailAddress? emailAddress);

    Task<bool> ExistsAsync(
        UserId userId,
        CancellationToken cancellationToken = default);

    Task<UserDetailsReadModel> LoadUserDetailsAsync(
        UserId userId,
        CancellationToken cancellationToken = default);

    Task<UserAuthDetailsReadModel> LoadUserAuthDetailsAsync(
        UserId userId,
        CancellationToken cancellationToken = default);

    Task<UserStatusDetailsReadModel> LoadUserStatusDetailsAsync(
        UserId userId,
        CancellationToken cancellationToken = default);

    Task<UserAuthDetailsReadModel?> FindUserAuthDetailsAsync(
        EmailAddress emailAddress,
        CancellationToken cancellationToken = default);
}