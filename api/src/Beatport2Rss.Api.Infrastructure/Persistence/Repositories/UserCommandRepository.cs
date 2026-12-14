using System.Data;

using Beatport2Rss.Api.Application.Interfaces.Persistence.Repositories;
using Beatport2Rss.Api.Domain.Users;
using Beatport2Rss.Common.Domain.Common;
using Beatport2Rss.Common.Domain.Users;
using Beatport2Rss.Common.EntityFrameworkCore.Persistence.Repositories;

using Microsoft.EntityFrameworkCore;

namespace Beatport2Rss.Api.Infrastructure.Persistence.Repositories;

internal sealed class UserCommandRepository(ApiDbContext context) :
    CommandRepository<User, UserId>(context.Users),
    IUserCommandRepository
{
    public Task<bool> ExistsAsync(
        UserId userId,
        EmailAddress emailAddress,
        CancellationToken cancellationToken = default) =>
        ExistsAsync(
            user => user.Id == userId && user.EmailAddress == emailAddress,
            cancellationToken);

    public Task<bool> ExistsAsync(
        EmailAddress emailAddress,
        CancellationToken cancellationToken = default) =>
        ExistsAsync(
            user => user.EmailAddress == emailAddress,
            cancellationToken);

    public Task<bool> ExistsExceptAsync(
        EmailAddress emailAddress,
        UserId exceptUserId,
        CancellationToken cancellationToken = default) =>
        ExistsAsync(
            user =>
                user.EmailAddress == emailAddress &&
                user.Id != exceptUserId,
            cancellationToken);

    public Task<User> LoadAsync(
        UserId userId,
        CancellationToken cancellationToken = default) =>
        LoadAsync(
            user => user.Id == userId,
            cancellationToken);

    Task IUserCommandRepository.AddAsync(
        User user,
        CancellationToken cancellationToken) =>
        AddAsync(user, cancellationToken);

    public async Task SaveDeactivationAsync(UserId userId, CancellationToken cancellationToken = default)
    {
        await using var transaction = context.Database.CurrentTransaction is null
            ? await context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken)
            : null;

        // Serialize deactivation with session inserts that lock the user through the foreign key.
        await context.Database.ExecuteSqlAsync(
            $"""SELECT "Id" FROM api."Users" WHERE "Id" = {userId.Value} FOR UPDATE""", cancellationToken);
        await context.SaveChangesAsync(cancellationToken);
        await context.Sessions
            .Where(session => session.UserId == userId && session.AbsoluteExpiresAt != null)
            .ExecuteDeleteAsync(cancellationToken);

        if (transaction is not null)
        {
            await transaction.CommitAsync(cancellationToken);
        }
    }
}
