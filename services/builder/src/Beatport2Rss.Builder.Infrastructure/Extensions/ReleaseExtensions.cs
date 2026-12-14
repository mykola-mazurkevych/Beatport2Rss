using Beatport2Rss.Builder.Domain.Common;
using Beatport2Rss.Builder.Domain.Feeds;
using Beatport2Rss.Builder.Domain.Releases;
using Beatport2Rss.Builder.Domain.Subscriptions;
using Beatport2Rss.Common.Domain.Subscriptions;

namespace Beatport2Rss.Builder.Infrastructure.Extensions;

internal static class ReleaseExtensions
{
    extension(Release release)
    {
        public IEnumerable<Subscription> GetCommonArtists(IReadOnlyDictionary<SubscriptionId, Subscription> subscriptions)
        {
            {
                var commonArtistIds = release.Tracks.First().Artists
                    .Where(trackArtist => trackArtist.Type == ArtistType.Artist)
                    .Select(trackArtist => trackArtist.ArtistId)
                    .ToHashSet();

                foreach (var track in release.Tracks.Skip(1))
                {
                    var trackArtistIds = track.Artists
                        .Where(trackArtist => trackArtist.Type == ArtistType.Artist)
                        .Select(trackArtist => trackArtist.ArtistId);
                    commonArtistIds.IntersectWith(trackArtistIds);

                    if (commonArtistIds.Count == 0)
                    {
                        break;
                    }
                }

                return commonArtistIds.Select(subscriptionId => subscriptions[subscriptionId]);
            }
        }

        public IEnumerable<Subscription> GetFeedSubscriptions(
            Feed feed,
            IReadOnlyDictionary<SubscriptionId, Subscription> subscriptions)
        {
            var feedSubscriptionIds = feed.Subscriptions
                .Select(feedSubscription => feedSubscription.SubscriptionId)
                .ToHashSet();
            var releaseSubscriptionIds = release.Artists
                .Select(artist => artist.ArtistId)
                .Append(release.LabelId)
                .Union(release.Tracks
                    .SelectMany(track => track.Artists)
                    .Select(trackArtist => trackArtist.ArtistId))
                .ToHashSet();

            feedSubscriptionIds.IntersectWith(releaseSubscriptionIds);

            return feedSubscriptionIds.Select(subscriptionId => subscriptions[subscriptionId]);
        }
    }
}
