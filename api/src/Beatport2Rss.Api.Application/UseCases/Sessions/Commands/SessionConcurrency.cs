using Beatport2Rss.Api.Domain.Sessions;

using Microsoft.EntityFrameworkCore;

namespace Beatport2Rss.Api.Application.UseCases.Sessions.Commands;

internal static class SessionConcurrency
{
    public static async Task<T> RetryAsync<T>(Func<Task<T>> operation, CancellationToken cancellationToken)
    {
        const int maxRetries = 3;
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                return await operation();
            }
            catch (DbUpdateConcurrencyException exception) when (
                attempt < maxRetries && exception.Entries.Count == 1 && exception.Entries[0].Entity is Session)
            {
                await exception.Entries[0].ReloadAsync(cancellationToken);
            }
        }
    }
}
