using Beatport2Rss.Builder.Domain.Common;
using Beatport2Rss.Builder.Domain.Feeds;
using Beatport2Rss.Builder.Domain.Releases;
using Beatport2Rss.Builder.Domain.Subscriptions;
using Beatport2Rss.Common.Domain.Subscriptions;

namespace Beatport2Rss.Builder.Infrastructure.Extensions;

internal static class ReleaseExtensions
{
    internal const string VariousArtists = "VA";

    extension(Release release)
    {
        public string GetReleaseArtists(IReadOnlyDictionary<SubscriptionId, Subscription> subscriptions)
        {
            var releaseArtists = release.Tracks.First().Artists
                .Where(trackArtist => trackArtist.Type == ArtistType.Artist)
                .Select(trackArtist => trackArtist.ArtistId)
                .ToHashSet();

            foreach (var track in release.Tracks.Skip(1))
            {
                var trackArtistIds = track.Artists
                    .Where(trackArtist => trackArtist.Type == ArtistType.Artist)
                    .Select(trackArtist => trackArtist.ArtistId);
                releaseArtists.IntersectWith(trackArtistIds);
            }

            return releaseArtists.Count == 0
                ? VariousArtists
                : string.Join(
                    separator: ", ",
                    releaseArtists
                        .Select(artistId => subscriptions[artistId].Name.Value)
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .Order(StringComparer.OrdinalIgnoreCase));
        }

        public IEnumerable<Subscription> GetFeedSubscriptions(
            Feed feed,
            IReadOnlyDictionary<SubscriptionId, Subscription> subscriptions) =>
            release.Artists
                .Select(artist => artist.ArtistId)
                .Append(release.LabelId)
                .Where(subscriptionId => feed.Subscriptions.Any(feedSubscription => feedSubscription.SubscriptionId == subscriptionId))
                .Distinct()
                .Select(subscriptionId => subscriptions[subscriptionId]);

        public string GetTitle(IReadOnlyDictionary<SubscriptionId, Subscription> subscriptions) =>
            $"{release.GetReleaseArtists(subscriptions)} - {release.Name}";
    }
}