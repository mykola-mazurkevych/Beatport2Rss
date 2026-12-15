using Beatport2Rss.Api.Application.Interfaces.Persistence.Repositories;
using Beatport2Rss.Api.Domain.Sessions;
using Beatport2Rss.Common.Domain.Users;
using Beatport2Rss.Common.EntityFrameworkCore.Persistence.Repositories;
using Beatport2Rss.Common.Miscellaneous.Interfaces;

using Microsoft.EntityFrameworkCore;

namespace Beatport2Rss.Api.Infrastructure.Persistence.Repositories;

internal sealed class SessionCommandRepository(
    IClock clock,
    ApiDbContext context) :
    CommandRepository<Session, SessionId>(context.Sessions),
    ISessionCommandRepository
{
    public Task<Session> LoadAsync(
        SessionId sessionId,
        CancellationToken cancellationToken = default) =>
        LoadAsync(
            session => session.Id == sessionId,
            cancellationToken);

    Task ISessionCommandRepository.AddAsync(
        Session session,
        CancellationToken cancellationToken) =>
        AddAsync(session, cancellationToken);

    public async Task<bool> RecordActivityAsync(SessionId sessionId, CancellationToken cancellationToken = default)
    {
        var now = clock.UtcNow;
        var updated = await context.Sessions
            .Where(session => session.Id == sessionId
                && session.IdleTimeoutInDays != null
                && session.AbsoluteExpiresAt > now
                && session.RefreshTokenExpiresAt > now)
            .ExecuteUpdateAsync(
                update => update.SetProperty(
                    session => session.RefreshTokenExpiresAt,
                    session => now.AddDays(session.IdleTimeoutInDays!.Value) <= session.RefreshTokenExpiresAt
                        ? session.RefreshTokenExpiresAt
                        : now.AddDays(session.IdleTimeoutInDays!.Value) < session.AbsoluteExpiresAt
                            ? now.AddDays(session.IdleTimeoutInDays!.Value)
                            : session.AbsoluteExpiresAt!.Value),
                cancellationToken);

        return updated > 0;
    }

    public Task DeleteAsync(
        UserId userId,
        CancellationToken cancellationToken = default) =>
        DeleteAsync(
            session => session.UserId == userId,
            cancellationToken);

    public Task DeleteExpiredAsync(CancellationToken cancellationToken = default) =>
        DeleteAsync(
            session => session.RefreshTokenExpiresAt < clock.UtcNow,
            cancellationToken);
}
