using Beatport2Rss.Api.Application.Interfaces.Services.Security;
using Beatport2Rss.Api.Infrastructure.Options;
using Beatport2Rss.Api.Infrastructure.Persistence;
using Beatport2Rss.Common.Domain.Users;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Beatport2Rss.Api.Infrastructure.Services.Security;

internal sealed class AdminIdentityService(
    ApiDbContext dbContext,
    IOptions<AdminOptions> options) :
    IAdminIdentityService
{
    public async Task<bool> IsAdministratorAsync(UserId userId, CancellationToken cancellationToken = default)
    {
        var configuredEmail = options.Value.EmailAddress;
        if (string.IsNullOrWhiteSpace(configuredEmail))
        {
            return false;
        }

        var user = await dbContext.Users.AsNoTracking()
            .SingleOrDefaultAsync(user => user.Id == userId, cancellationToken);
        if (user is null || !StringComparer.OrdinalIgnoreCase.Equals(user.EmailAddress.Value, configuredEmail))
        {
            return false;
        }

        var confirmedAddresses = await dbContext.EmailConfirmations.AsNoTracking()
            .Where(confirmation => confirmation.UserId == userId && confirmation.ConfirmedAt != null)
            .Select(confirmation => confirmation.EmailAddress)
            .ToListAsync(cancellationToken);

        return confirmedAddresses.Contains(user.EmailAddress);
    }
}
