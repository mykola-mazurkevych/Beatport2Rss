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

    public async Task<Session?> FindForUpdateAsync(SessionId sessionId, CancellationToken cancellationToken = default)
    {
        var rows = await context.Sessions.FromSql(
            $"""SELECT * FROM api."Sessions" WHERE "Id" = {sessionId.Value} FOR UPDATE""")
            .ToListAsync(cancellationToken);
        return rows.SingleOrDefault();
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
