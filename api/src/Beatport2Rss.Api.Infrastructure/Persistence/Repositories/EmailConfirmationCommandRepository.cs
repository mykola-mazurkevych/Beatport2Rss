using Beatport2Rss.Api.Application.Interfaces.Persistence.Repositories;
using Beatport2Rss.Api.Domain.EmailConfirmations;
using Beatport2Rss.Common.EntityFrameworkCore.Persistence.Repositories;

using Microsoft.EntityFrameworkCore;

namespace Beatport2Rss.Api.Infrastructure.Persistence.Repositories;

internal sealed class EmailConfirmationCommandRepository(DbSet<EmailConfirmation> emailConfirmations) :
    CommandRepository<EmailConfirmation, EmailConfirmationId>(emailConfirmations),
    IEmailConfirmationCommandRepository
{
    Task IEmailConfirmationCommandRepository.AddAsync(EmailConfirmation emailConfirmation, CancellationToken cancellationToken) =>
        AddAsync(emailConfirmation, cancellationToken);
}
