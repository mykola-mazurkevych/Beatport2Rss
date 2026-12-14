using Beatport2Rss.Builder.Application.Interfaces.Persistence.Repositories;
using Beatport2Rss.Builder.Domain.Subscriptions;
using Beatport2Rss.Common.Domain.Beatport;
using Beatport2Rss.Common.Domain.Subscriptions;
using Beatport2Rss.Common.EntityFrameworkCore.Persistence.Repositories;

using Microsoft.EntityFrameworkCore;

namespace Beatport2Rss.Builder.Infrastructure.Persistence.Repositories;

internal sealed class SubscriptionCommandRepository(DbSet<Subscription> subscriptions) :
    CommandRepository<Subscription, SubscriptionId>(subscriptions),
    ISubscriptionCommandRepository
{
    private readonly DbSet<Subscription> _subscriptions = subscriptions;

    public async Task<IReadOnlyCollection<Subscription>> FindAllWithTagsAsync(
        IEnumerable<SubscriptionId> subscriptionIds,
        CancellationToken cancellationToken = default) =>
        await _subscriptions
            .Include(subscription => subscription.Tags)
            .Where(subscription => subscriptionIds.Contains(subscription.Id))
            .ToListAsync(cancellationToken);

    public Task<IEnumerable<Subscription>> FindAllAsync(
        IEnumerable<BeatportId> beatportIds,
        CancellationToken cancellationToken = default) =>
        FindAllAsync(subscription => beatportIds.Contains(subscription.BeatportId), cancellationToken);
}
