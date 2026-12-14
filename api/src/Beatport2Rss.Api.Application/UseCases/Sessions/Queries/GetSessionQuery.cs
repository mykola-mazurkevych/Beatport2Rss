using Beatport2Rss.Api.Application.Interfaces.Persistence.Repositories;
using Beatport2Rss.Api.Domain.Sessions;
using Beatport2Rss.Common.Domain.Common;
using Beatport2Rss.Common.Domain.Users;

using FluentResults;

using Mediator;

namespace Beatport2Rss.Api.Application.UseCases.Sessions.Queries;

public sealed record GetSessionQuery(
    UserId UserId,
    SessionId SessionId) :
    IQuery<Result<GetSessionResponse>>;

public sealed record GetSessionResponse(
    SessionId SessionId,
    DateTimeOffset CreatedAt,
    EmailAddress EmailAddress,
    string? FirstName,
    string? LastName,
    string? UserAgent,
    string? IpAddress,
    bool IsExpired);

internal sealed class GetSessionQueryHandler(
    ISessionQueryRepository sessionQueryRepository) :
    IQueryHandler<GetSessionQuery, Result<GetSessionResponse>>
{
    public async ValueTask<Result<GetSessionResponse>> Handle(
        GetSessionQuery query,
        CancellationToken cancellationToken = default)
    {
        var sessionDetails = await sessionQueryRepository.LoadSessionDetailsAsync(query.UserId, query.SessionId, cancellationToken);

        return new GetSessionResponse(
            sessionDetails.Id,
            sessionDetails.CreatedAt,
            sessionDetails.EmailAddress,
            sessionDetails.FirstName,
            sessionDetails.LastName,
            sessionDetails.UserAgent,
            sessionDetails.IpAddress,
            sessionDetails.IsExpired);
    }
}
