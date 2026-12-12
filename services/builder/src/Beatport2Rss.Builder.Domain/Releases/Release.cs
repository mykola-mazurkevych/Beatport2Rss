using Beatport2Rss.Builder.Domain.Tracks;
using Beatport2Rss.Common.Domain.Beatport;
using Beatport2Rss.Common.Domain.Exceptions;
using Beatport2Rss.Common.Domain.Interfaces;
using Beatport2Rss.Common.Domain.Releases;
using Beatport2Rss.Common.Domain.Subscriptions;

using Light.GuardClauses;

namespace Beatport2Rss.Builder.Domain.Releases;

public sealed class Release :
    IAggregateRoot<ReleaseId>
{
    private readonly HashSet<ReleaseArtist> _artists = [];
    private readonly HashSet<Track> _tracks = [];

    private Release()
    {
    }

    private Release(
        IEnumerable<ReleaseArtist> artists,
        IEnumerable<Track> tracks)
    {
        _artists = [.. artists];
        _tracks = [.. tracks];
        _tracks.Count.MustBeGreaterThan(0,
            (_, _) => new AggregateInvariantViolationException("A release must contain at least one track."));
    }

    public ReleaseId Id { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public BeatportId BeatportId { get; private set; }
    public BeatportSlug BeatportSlug { get; private set; }
    public Uri BeatportUri { get; private set; } = null!;

    public ReleaseName Name { get; private set; }
    public DateOnly ReleaseDate { get; private set; }

    public SubscriptionId LabelId { get; private set; }
    public CatalogNumber CatalogNumber { get; private set; }

    public Uri ImageUri { get; private set; } = null!;

    public int TracksCount { get; private set; }
    public string? Description { get; private set; }

    public IReadOnlyCollection<ReleaseArtist> Artists => _artists.AsReadOnly();
    public IReadOnlyCollection<Track> Tracks => _tracks.AsReadOnly();

    public static Release Create(
        ReleaseId id,
        DateTimeOffset createdAt,
        BeatportId beatportId,
        BeatportSlug beatportSlug,
        Uri beatportUri,
        ReleaseName name,
        DateOnly releaseDate,
        SubscriptionId labelId,
        CatalogNumber catalogNumber,
        Uri imageUri,
        int tracksCount,
        string? description,
        IEnumerable<ReleaseArtist> artists,
        IEnumerable<Track> tracks) =>
        new(artists, tracks)
        {
            Id = id,
            CreatedAt = createdAt,
            BeatportId = beatportId,
            BeatportSlug = beatportSlug,
            BeatportUri = beatportUri,
            Name = name,
            ReleaseDate = releaseDate,
            LabelId = labelId,
            CatalogNumber = catalogNumber,
            ImageUri = imageUri,
            TracksCount = tracksCount,
            Description = description,
        };
}