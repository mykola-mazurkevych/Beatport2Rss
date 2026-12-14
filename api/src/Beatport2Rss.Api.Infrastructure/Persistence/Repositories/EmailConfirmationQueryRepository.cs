using Beatport2Rss.Api.Application.Interfaces.Persistence.Repositories;
using Beatport2Rss.Api.Application.ReadModels.EmailConfirmations;
using Beatport2Rss.Api.Domain.EmailConfirmations;
using Beatport2Rss.Api.Infrastructure.Persistence.QueryModels;
using Beatport2Rss.Common.EntityFrameworkCore.Persistence.Repositories;

namespace Beatport2Rss.Api.Infrastructure.Persistence.Repositories;

internal sealed class EmailConfirmationQueryRepository(IQueryable<EmailConfirmationQueryModel> emailConfirmationQueryModels) :
    QueryRepository<EmailConfirmationQueryModel, EmailConfirmationId>(emailConfirmationQueryModels),
    IEmailConfirmationQueryRepository
{
    public Task<EmailConfirmationReadModel?> FindAsync(EmailConfirmationId emailConfirmationId, CancellationToken cancellationToken = default) =>
        FindAsync(
            emailConfirmationQueryModel => emailConfirmationQueryModel.Id == emailConfirmationId,
            emailConfirmationQueryModel => new EmailConfirmationReadModel(
                emailConfirmationQueryModel.Id,
                emailConfirmationQueryModel.FirstName,
                emailConfirmationQueryModel.LastName,
                emailConfirmationQueryModel.EmailAddress,
                emailConfirmationQueryModel.ExpiresAt,
                emailConfirmationQueryModel.ConfirmedAt),
            cancellationToken);
}
