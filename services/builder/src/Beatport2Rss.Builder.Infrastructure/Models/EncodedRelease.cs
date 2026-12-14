// ReSharper disable UnusedMember.Global

using System.Globalization;
using System.Net;

using Beatport2Rss.Builder.Domain.Releases;
using Beatport2Rss.Builder.Domain.Subscriptions;
using Beatport2Rss.Builder.Domain.Tags;
using Beatport2Rss.Builder.Infrastructure.Extensions;
using Beatport2Rss.Common.Domain.Subscriptions;
using Beatport2Rss.Common.Domain.Tags;

namespace Beatport2Rss.Builder.Infrastructure.Models;

internal sealed class EncodedRelease(
    Release release,
    IReadOnlyDictionary<SubscriptionId, Subscription> subscriptions,
    IReadOnlyDictionary<TagId, Tag> tags)
{
    public string Name => WebUtility.HtmlEncode(release.Name.Value);

    public string ImageUri => WebUtility.HtmlEncode(release.ImageUri.ToString());

    public bool HasCommonArtists => release
        .GetCommonArtists(subscriptions)
        .Any();

    public IEnumerable<EncodedSubscription> Artists => release
        .GetCommonArtists(subscriptions)
        .Select(artist => new EncodedSubscription(artist, tags));

    public EncodedSubscription Label { get; } = new(subscriptions[release.LabelId], tags);

    public string CatalogNumber => WebUtility.HtmlEncode(release.CatalogNumber.Value);

    public string ReleaseDate => release.ReleaseDate.ToString("dd-MM-yyyy", CultureInfo.InvariantCulture);

    public IEnumerable<EncodedTrack> Tracks => release.Tracks
        .OrderBy(track => track.Number)
        .Select(track => new EncodedTrack(track, subscriptions, tags));

    public string SearchQuery
    {
        get
        {
            var artistNames = release.GetCommonArtists(subscriptions).Select(artist => artist.Name.Value).ToCsv();
            return WebUtility.HtmlEncode(WebUtility.UrlEncode($"{artistNames} {release.Name.Value}".Trim()));
        }
    }
}
