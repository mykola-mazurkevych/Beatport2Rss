using System.Reflection;
using System.Xml.Linq;

using Beatport2Rss.Builder.Domain.Common;
using Beatport2Rss.Builder.Domain.Feeds;
using Beatport2Rss.Builder.Domain.Releases;
using Beatport2Rss.Builder.Domain.Subscriptions;
using Beatport2Rss.Builder.Domain.Tags;
using Beatport2Rss.Builder.Domain.Tracks;
using Beatport2Rss.Builder.Infrastructure.Options;
using Beatport2Rss.Builder.Infrastructure.Services;
using Beatport2Rss.Common.Domain.Beatport;
using Beatport2Rss.Common.Domain.Common;
using Beatport2Rss.Common.Domain.Feeds;
using Beatport2Rss.Common.Domain.Genres;
using Beatport2Rss.Common.Domain.Releases;
using Beatport2Rss.Common.Domain.Subscriptions;
using Beatport2Rss.Common.Domain.Tags;
using Beatport2Rss.Common.Domain.Users;
using Beatport2Rss.Common.Scriban.Services;

using Microsoft.Extensions.Options;

using Xunit;

namespace Beatport2Rss.Builder.Application.UnitTests.Services;

public sealed class RssFeedDocumentContentGeneratorTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 4, 5, 37, 17, TimeSpan.Zero);
    private static readonly Uri Website = new("https://example.com/");
    private static readonly XNamespace Atom = "http://www.w3.org/2005/Atom";
    private static readonly XNamespace DublinCore = "http://purl.org/dc/elements/1.1/";
    private static readonly XNamespace Media = "http://search.yahoo.com/mrss/";

    [Fact]
    public async Task GenerateAsync_ShouldProduceRssWithSafeHtmlAndFeedCategories()
    {
        var fixture = new Fixture();
        var tag = fixture.AddTag("UK & EU");
        var artist = fixture.AddSubscription("Artist <One>", SubscriptionType.Artist, tag.Id);
        var guest = fixture.AddSubscription("Guest", SubscriptionType.Artist);
        var remixer = fixture.AddSubscription("Remixer", SubscriptionType.Artist, tag.Id);
        var label = fixture.AddSubscription("Label", SubscriptionType.Label, tag.Id);
        fixture.Feed.AddSubscription(artist.Id);
        fixture.Feed.AddSubscription(label.Id);
        var release = fixture.CreateRelease(label.Id,
            [Ref(artist), Ref(guest), Ref(remixer, ArtistType.Remixer)],
            [
                fixture.CreateTrack(2, [Ref(artist), Ref(guest), Ref(remixer, ArtistType.Remixer)], TimeSpan.FromMinutes(65)),
                fixture.CreateTrack(1, [Ref(artist)], TimeSpan.FromMinutes(5) + TimeSpan.FromSeconds(7)),
            ]);

        var content = await fixture.Generator.GenerateAsync(
            fixture.Feed, [release], fixture.Subscriptions, fixture.Tags, TestContext.Current.CancellationToken);
        var document = XDocument.Parse(content);
        var channel = document.Root!.Element("channel")!;
        var item = Assert.Single(channel.Elements("item"));
        var html = item.Element("description")!.Value;

        Assert.False(content.StartsWith('\uFEFF', StringComparison.Ordinal));
        Assert.Equal("utf-8", document.Declaration!.Encoding);
        Assert.Equal("2.0", document.Root.Attribute("version")!.Value);
        Assert.Equal("My feed", channel.Element("title")!.Value);
        Assert.Equal(Website.AbsoluteUri, channel.Element("link")!.Value);
        Assert.Equal("Beatport releases feed built by Author", channel.Element("description")!.Value);
        Assert.Null(channel.Element("managingEditor"));
        Assert.Equal("Author", channel.Element(DublinCore + "creator")!.Value);
        Assert.Equal(fixture.Feed.Id.ToString(), channel.Element(Atom + "id")!.Value);
        Assert.Equal($"{fixture.Feed.Id}/{release.Id}", item.Element("guid")!.Value);
        Assert.Equal("false", item.Element("guid")!.Attribute("isPermaLink")!.Value);
        Assert.Equal("Release & Song", item.Element("title")!.Value);
        Assert.Equal("Fri, 04 Dec 2026 05:37:17 Z", item.Element("pubDate")!.Value);
        Assert.Equal(release.BeatportUri.AbsoluteUri, item.Element("link")!.Value);
        Assert.Null(item.Element("image"));
        Assert.Equal(release.ImageUri.AbsoluteUri, item.Element(Media + "thumbnail")!.Attribute("url")!.Value);
        Assert.Equal(["Artist <One>", "Label"], item.Elements("category").Select(category => category.Value));
        Assert.Matches("""<p>Artist &lt;One&gt; \[UK &amp; EU\]</p>\s*<img alt="Release &amp; Song" """, html);
        Assert.DoesNotContain("<b>Name:</b>", html, StringComparison.Ordinal);
        Assert.Contains("<b>Label:</b> Label [UK &amp; EU]", html, StringComparison.Ordinal);
        Assert.Contains("<b>Catalog:</b> CAT01", html, StringComparison.Ordinal);
        Assert.Contains("<b>Released:</b> 03-12-2026", html, StringComparison.Ordinal);
        var table = XElement.Parse(html[html.IndexOf("<table>", StringComparison.Ordinal)..(html.IndexOf("</table>", StringComparison.Ordinal) + "</table>".Length)]
            .Replace("<br>", "<br />", StringComparison.Ordinal));
        Assert.Collection(table.Descendants("tr"),
            row => Assert.Equal(["01", "Track <1> (Original Mix)Artist <One> [UK & EU]", "05:07"],
                row.Elements("td").Select(cell => cell.Value)),
            row =>
            {
                var cells = row.Elements("td").ToArray();
                Assert.Equal(["02", "Track <2> (Original Mix)Artist <One> [UK & EU], Guest, Remixer [UK & EU]", "01:05:00"],
                    cells.Select(cell => cell.Value));
                Assert.NotNull(cells[1].Element("br"));
            });
        Assert.Contains("q=Artist+%3COne%3E+Release+%26+Song", html, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task GenerateAsync_ShouldPreferArtistRoleWhenCreditHasBothRoles()
    {
        var fixture = new Fixture();
        var artist = fixture.AddSubscription("Zed", SubscriptionType.Artist);
        var other = fixture.AddSubscription("Alpha", SubscriptionType.Artist);
        var remixer = fixture.AddSubscription("Beta", SubscriptionType.Artist, fixture.AddTag("Remix").Id);
        var label = fixture.AddSubscription("Label", SubscriptionType.Label);
        var release = fixture.CreateRelease(
            label.Id,
            [Ref(artist), Ref(other)],
            [
                fixture.CreateTrack(2, [Ref(other), Ref(artist)]),
                fixture.CreateTrack(1, [Ref(other, ArtistType.Remixer), Ref(artist), Ref(other), Ref(remixer, ArtistType.Remixer)]),
            ]);

        var item = await ItemAsync(fixture, release);

        var html = item.Element("description")!.Value;
        Assert.Matches("<p>(?:Alpha, Zed|Zed, Alpha)</p>", html);
        Assert.Contains("<b>Track &lt;1&gt; (Original Mix)</b><br>Alpha, Zed, Beta [Remix]</td>", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GenerateAsync_ShouldOmitReleaseArtistsAndSearchByReleaseNameWithoutCommonArtists()
    {
        var fixture = new Fixture();
        var first = fixture.AddSubscription("First", SubscriptionType.Artist);
        var second = fixture.AddSubscription("Second", SubscriptionType.Artist);
        var label = fixture.AddSubscription("Label", SubscriptionType.Label);
        var release = fixture.CreateRelease(
            label.Id,
            [Ref(first), Ref(second)],
            [fixture.CreateTrack(1, [Ref(first)]), fixture.CreateTrack(2, [Ref(second)])]);

        var item = await ItemAsync(fixture, release);
        var html = item.Element("description")!.Value;

        Assert.Equal("Release & Song", item.Element("title")!.Value);
        Assert.Matches("<div[^>]*>\\s*<img ", html);
        Assert.Contains("<b>Track &lt;1&gt; (Original Mix)</b><br>First</td>", html, StringComparison.Ordinal);
        Assert.Contains("<b>Track &lt;2&gt; (Original Mix)</b><br>Second</td>", html, StringComparison.Ordinal);
        Assert.Contains("q=Release+%26+Song", html, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task GenerateAsync_ShouldShowRemixerInTrackCreditsButNotAsCommonArtist()
    {
        var fixture = new Fixture();
        var artist = fixture.AddSubscription("Artist", SubscriptionType.Artist);
        var label = fixture.AddSubscription("Label", SubscriptionType.Label);
        var release = fixture.CreateRelease(
            label.Id,
            [Ref(artist)],
            [fixture.CreateTrack(1, [Ref(artist)]), fixture.CreateTrack(2, [Ref(artist, ArtistType.Remixer)])]);

        var item = await ItemAsync(fixture, release);

        var html = item.Element("description")!.Value;
        Assert.Matches("<div[^>]*>\\s*<img ", html);
        Assert.Contains("<b>Track &lt;2&gt; (Original Mix)</b><br>Artist</td>", html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Beatport releases feed")]
    [InlineData(null)]
    public async Task GenerateAsync_ShouldAllowEmptyFeedWithoutAuthor(string? description)
    {
        var fixture = new Fixture();
        fixture.Feed.UpdateAuthorName(null);
        fixture.Feed.UpdateDescription(description);

        var content = await fixture.Generator.GenerateAsync(
            fixture.Feed, [], [], [], TestContext.Current.CancellationToken);
        var channel = XDocument.Parse(content).Root!.Element("channel")!;

        Assert.Equal(description ?? string.Empty, channel.Element("description")!.Value);
        Assert.Equal(Website.AbsoluteUri, channel.Element("link")!.Value);
        Assert.Null(channel.Element("managingEditor"));
        Assert.Null(channel.Element(DublinCore + "creator"));
        Assert.Empty(channel.Elements("item"));
    }

    [Theory]
    [InlineData("/release", "https://example.com/image.jpg")]
    [InlineData("https://www.beatport.com/release/test/1", "ftp://example.com/image.jpg")]
    public async Task GenerateAsync_ShouldSerializeReleaseUrisWithoutAdditionalValidation(
        string beatportAddress,
        string imageAddress)
    {
        var fixture = new Fixture();
        var label = fixture.AddSubscription("Label", SubscriptionType.Label);
        var release = fixture.CreateRelease(
            label.Id,
            [],
            [fixture.CreateTrack(1, [])],
            new Uri(beatportAddress, UriKind.RelativeOrAbsolute),
            new Uri(imageAddress));

        var item = await ItemAsync(fixture, release);

        Assert.Equal(beatportAddress, item.Element("link")!.Value);
        Assert.Equal(imageAddress, item.Element(Media + "thumbnail")!.Attribute("url")!.Value);
    }

    [Fact]
    public async Task GenerateAsync_ShouldRejectMissingArtistSubscription()
    {
        var fixture = new Fixture();
        var artist = fixture.AddSubscription("Artist", SubscriptionType.Artist);
        var label = fixture.AddSubscription("Label", SubscriptionType.Label);
        var release = fixture.CreateRelease(label.Id, [Ref(artist)], [fixture.CreateTrack(1, [Ref(artist)])]);

        var exception = await Assert.ThrowsAsync<TargetInvocationException>(() =>
            fixture.Generator.GenerateAsync(
                fixture.Feed, [release], [label], [], TestContext.Current.CancellationToken));
        var cause = Assert.IsType<KeyNotFoundException>(exception.InnerException);
        Assert.Contains(artist.Id.ToString(), cause.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GenerateAsync_ShouldNotRequireUnusedFeedSubscriptions()
    {
        var fixture = new Fixture();
        fixture.Feed.AddSubscription(SubscriptionId.Create(Guid.NewGuid()));
        var label = fixture.AddSubscription("Label", SubscriptionType.Label);
        var release = fixture.CreateRelease(label.Id, [], [fixture.CreateTrack(1, [])]);

        var item = await ItemAsync(fixture, release);

        Assert.Empty(item.Elements("category"));
        Assert.Contains("<b>Label:</b> Label", item.Element("description")!.Value, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GenerateAsync_ShouldIgnoreUnavailableTagsAndKeepVisibleTags()
    {
        var fixture = new Fixture();
        var visible = fixture.AddTag("Visible");
        var excluded = Tag.Create(
            TagId.Create(Guid.NewGuid()),
            Now,
            UserId.Create(Guid.NewGuid()),
            TagName.Create("Other user's tag"));
        fixture.Tags.Add(excluded);
        var missingTagId = TagId.Create(Guid.NewGuid());
        var artist = fixture.AddSubscription("Artist", SubscriptionType.Artist, excluded.Id, visible.Id);
        var label = fixture.AddSubscription("Label", SubscriptionType.Label, excluded.Id, missingTagId);
        var release = fixture.CreateRelease(
            label.Id,
            [Ref(artist)],
            [fixture.CreateTrack(1, [Ref(artist)])]);

        var html = (await ItemAsync(fixture, release)).Element("description")!.Value;

        Assert.Contains("<p>Artist [Visible]</p>", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Other", html, StringComparison.Ordinal);
    }

    private static async Task<XElement> ItemAsync(Fixture fixture, Release release)
    {
        var content = await fixture.Generator.GenerateAsync(
            fixture.Feed, [release], fixture.Subscriptions, fixture.Tags, TestContext.Current.CancellationToken);
        return XDocument.Parse(content).Root!.Element("channel")!.Element("item")!;
    }

    private static (SubscriptionId ArtistId, ArtistType Type) Ref(Subscription subscription, ArtistType type = ArtistType.Artist) =>
        (subscription.Id, type);

    private sealed class Fixture
    {
        private readonly ReleaseId _releaseId = ReleaseId.Create(Guid.NewGuid());

        public RssFeedDocumentContentGenerator Generator { get; } =
            new(Options.Create(new RssFeedOptions { Website = Website }), new TemplateLoader());

        public Feed Feed { get; } = Feed.Create(
            FeedId.Create(Guid.NewGuid()),
            Now,
            UserId.Create(Guid.NewGuid()),
            FeedName.Create("My feed"),
            Slug.Create("my-feed"),
            AuthorName.Create("Author"),
            "Beatport releases feed built by Author",
            FeedStatus.Active);

        public List<Subscription> Subscriptions { get; } = [];
        public List<Tag> Tags { get; } = [];

        public Tag AddTag(string name)
        {
            var tag = Tag.Create(TagId.Create(Guid.NewGuid()), Now, Feed.UserId, TagName.Create(name));
            Tags.Add(tag);
            return tag;
        }

        public Subscription AddSubscription(string name, SubscriptionType type, params TagId[] tags)
        {
            var subscription = Subscription.Create(
                SubscriptionId.Create(Guid.NewGuid()),
                Now,
                type,
                SubscriptionName.Create(name),
                BeatportId.Create(Subscriptions.Count + 1));
            foreach (var tagId in tags)
            {
                subscription.AddTag(tagId);
            }

            Subscriptions.Add(subscription);
            return subscription;
        }

        public Track CreateTrack(int number, IReadOnlyCollection<(SubscriptionId ArtistId, ArtistType Type)> artists, TimeSpan? length = null)
        {
            var trackId = TrackId.Create(Guid.NewGuid());
            return Track.Create(
                trackId,
                Now,
                _releaseId,
                number,
                TrackName.Create($"Track <{number}>"),
                MixName.Create("Original Mix"),
                length ?? TimeSpan.FromMinutes(5),
                new Uri("https://example.com/sample.mp3"),
                GenreId.Create(Guid.NewGuid()),
                artists.Select(artist => TrackArtist.Create(trackId, artist.ArtistId, artist.Type)));
        }

        public Release CreateRelease(
            SubscriptionId labelId,
            IReadOnlyCollection<(SubscriptionId ArtistId, ArtistType Type)> artists,
            IReadOnlyCollection<Track> tracks,
            Uri? beatportUri = null,
            Uri? imageUri = null) =>
            Release.Create(
                _releaseId,
                Now,
                BeatportId.Create(1),
                BeatportSlug.Create("test"),
                beatportUri ?? new Uri("https://www.beatport.com/release/test/1"),
                ReleaseName.Create("Release & Song"),
                new DateOnly(2026, 12, 3),
                labelId,
                CatalogNumber.Create("CAT01"),
                imageUri ?? new Uri("https://example.com/image.jpg"),
                tracks.Count,
                null,
                artists.Select(artist => ReleaseArtist.Create(_releaseId, artist.ArtistId, artist.Type)),
                tracks);
    }
}
