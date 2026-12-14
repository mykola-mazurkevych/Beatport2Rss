// ReSharper disable UnusedMember.Global

using System.Globalization;
using System.Net;

using Beatport2Rss.Builder.Domain.Common;
using Beatport2Rss.Builder.Domain.Subscriptions;
using Beatport2Rss.Builder.Domain.Tags;
using Beatport2Rss.Builder.Domain.Tracks;
using Beatport2Rss.Common.Domain.Subscriptions;
using Beatport2Rss.Common.Domain.Tags;

namespace Beatport2Rss.Builder.Infrastructure.Models;

internal sealed class EncodedTrack(
    Track track,
    IReadOnlyDictionary<SubscriptionId, Subscription> subscriptions,
    IReadOnlyDictionary<TagId, Tag> tags)
{
    public string Number => track.Number.ToString("D2", CultureInfo.InvariantCulture);

    public string Name => WebUtility.HtmlEncode(track.Name.Value);

    public string MixName => WebUtility.HtmlEncode(track.MixName.Value);

    public IEnumerable<EncodedSubscription> Artists =>
        track.Artists
            .Select(trackArtist => (trackArtist.Type, Subscription: subscriptions[trackArtist.ArtistId]))
            .OrderByDescending(trackArtist => trackArtist.Type == ArtistType.Artist)
            .ThenBy(trackArtist => trackArtist.Subscription.Name.Value, StringComparer.OrdinalIgnoreCase)
            .DistinctBy(trackArtist => trackArtist.Subscription.Id)
            .Select(trackArtist => new EncodedSubscription(trackArtist.Subscription, tags));

    public string Length => track.Length.Hours == 0
        ? track.Length.ToString(@"mm\:ss", CultureInfo.InvariantCulture)
        : track.Length.ToString("c", CultureInfo.InvariantCulture);
}
