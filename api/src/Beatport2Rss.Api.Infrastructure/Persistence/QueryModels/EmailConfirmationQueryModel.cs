using Beatport2Rss.Api.Domain.EmailConfirmations;
using Beatport2Rss.Common.Domain.Common;
using Beatport2Rss.Common.SharedKernel.Interfaces;

namespace Beatport2Rss.Api.Infrastructure.Persistence.QueryModels;

internal sealed record EmailConfirmationQueryModel(
    EmailConfirmationId Id,
    string? FirstName,
    string? LastName,
    EmailAddress EmailAddress,
    DateTimeOffset ExpiresAt,
    DateTimeOffset? ConfirmedAt) :
    IQueryModel<EmailConfirmationId>;
