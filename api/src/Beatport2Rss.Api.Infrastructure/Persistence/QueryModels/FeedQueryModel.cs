using Beatport2Rss.Common.Domain.Common;
using Beatport2Rss.Common.Domain.Feeds;
using Beatport2Rss.Common.Domain.Users;
using Beatport2Rss.Common.SharedKernel.Interfaces;

namespace Beatport2Rss.Api.Infrastructure.Persistence.QueryModels;

internal sealed record FeedQueryModel(
    FeedId Id,
    DateTimeOffset CreatedAt,
    UserId UserId,
    FeedName Name,
    Slug Slug,
    AuthorName? AuthorName,
    bool IsActive,
    int SubscriptionsCount,
    string? Description) :
    IQueryModel<FeedId>;
