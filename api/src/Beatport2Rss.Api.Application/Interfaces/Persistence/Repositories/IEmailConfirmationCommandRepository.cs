using Beatport2Rss.Api.Domain.EmailConfirmations;

namespace Beatport2Rss.Api.Application.Interfaces.Persistence.Repositories;

public interface IEmailConfirmationCommandRepository
{
    Task AddAsync(EmailConfirmation emailConfirmation, CancellationToken cancellationToken = default);
}