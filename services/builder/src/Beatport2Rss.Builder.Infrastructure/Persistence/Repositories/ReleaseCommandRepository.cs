using Beatport2Rss.Builder.Application.Interfaces.Persistence.Repositories;
using Beatport2Rss.Builder.Domain.Releases;
using Beatport2Rss.Common.Domain.Releases;
using Beatport2Rss.Common.Domain.Subscriptions;
using Beatport2Rss.Common.EntityFrameworkCore.Persistence.Repositories;

using Microsoft.EntityFrameworkCore;

namespace Beatport2Rss.Builder.Infrastructure.Persistence.Repositories;

internal sealed class ReleaseCommandRepository(DbSet<Release> releases) :
    CommandRepository<Release, ReleaseId>(releases),
    IReleaseCommandRepository
{
    private readonly DbSet<Release> _releases = releases;

    public async Task<IReadOnlyCollection<Release>> FindAllAsync(
        IReadOnlyCollection<SubscriptionId> subscriptionIds,
        CancellationToken cancellationToken = default) =>
        await _releases
            .Include(release => release.Artists)
            .Include(release => release.Tracks)
            .ThenInclude(track => track.Artists)
            .Where(release =>
                subscriptionIds.Contains(release.LabelId) ||
                release.Artists.Any(releaseArtist => subscriptionIds.Contains(releaseArtist.ArtistId)) ||
                release.Tracks.Any(track => track.Artists.Any(trackArtist => subscriptionIds.Contains(trackArtist.ArtistId))))
            .ToListAsync(cancellationToken);
}
