using Beatport2Rss.Common.Domain.Common;
using Beatport2Rss.Common.Domain.Tags;
using Beatport2Rss.Common.Domain.Users;
using Beatport2Rss.Common.SharedKernel.Interfaces;

namespace Beatport2Rss.Api.Infrastructure.Persistence.QueryModels;

internal sealed record TagQueryModel(
    TagId Id,
    DateTimeOffset CreatedAt,
    UserId UserId,
    TagName Name,
    Slug Slug) :
    IQueryModel<TagId>;
