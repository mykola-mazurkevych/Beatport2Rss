using Beatport2Rss.Common.Domain.Users;

namespace Beatport2Rss.Api.Application.Interfaces.Services.Security;

public interface IAdminIdentityService
{
    Task<bool> IsAdministratorAsync(UserId userId, CancellationToken cancellationToken = default);
}
