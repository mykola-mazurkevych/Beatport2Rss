namespace Beatport2Rss.Web.Application;

public interface ISessionClient
{
    Task<SessionResult> CreateAsync(string emailAddress, string password, CancellationToken cancellationToken);
    Task<SessionResult> RefreshAsync(SessionRefreshRequest request, CancellationToken cancellationToken);
    Task<SessionResult> DeleteAsync(string accessToken, CancellationToken cancellationToken);
    Task<SessionResult> GetCurrentAsync(string accessToken, CancellationToken cancellationToken);
}
