using Beatport2Rss.Api.Domain.Users;
using Beatport2Rss.Common.Domain.Common;
using Beatport2Rss.Common.Domain.Users;

namespace Beatport2Rss.Api.Application.Interfaces.Persistence.Repositories;

public interface IUserCommandRepository
{
    Task<bool> ExistsAsync(
        UserId userId,
        EmailAddress emailAddress,
        CancellationToken cancellationToken = default);

    Task<bool> ExistsAsync(
        EmailAddress emailAddress,
        CancellationToken cancellationToken = default);

    Task<bool> ExistsExceptAsync(
        EmailAddress emailAddress,
        UserId exceptUserId,
        CancellationToken cancellationToken = default);

    Task<User> LoadAsync(
        UserId userId,
        CancellationToken cancellationToken = default);

    Task<User?> FindAsync(
        UserId userId,
        CancellationToken cancellationToken = default);

    Task AddAsync(
        User user,
        CancellationToken cancellationToken = default);

    void Update(User user);

    Task<User?> FindForUpdateAsync(UserId userId, CancellationToken cancellationToken = default);

    void Delete(User user);
}
