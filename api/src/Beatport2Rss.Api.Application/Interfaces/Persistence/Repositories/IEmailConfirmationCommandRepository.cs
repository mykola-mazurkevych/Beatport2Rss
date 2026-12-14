using Beatport2Rss.Api.Domain.EmailConfirmations;

namespace Beatport2Rss.Api.Application.Interfaces.Persistence.Repositories;

public interface IEmailConfirmationCommandRepository
{
    Task<EmailConfirmation?> FindAsync(EmailConfirmationId id, CancellationToken cancellationToken = default);

    Task AddAsync(EmailConfirmation emailConfirmation, CancellationToken cancellationToken = default);
    void Update(EmailConfirmation emailConfirmation);
}
