using Microsoft.AspNetCore.Authentication;

namespace Beatport2Rss.Web.Application;

public interface ISessionTicketStorage
{
    Task<AuthenticationTicket?> ReadAsync(string key, CancellationToken cancellationToken);
    Task WriteAsync(string key, AuthenticationTicket ticket, CancellationToken cancellationToken);
    Task RemoveAsync(string key, CancellationToken cancellationToken);
}
