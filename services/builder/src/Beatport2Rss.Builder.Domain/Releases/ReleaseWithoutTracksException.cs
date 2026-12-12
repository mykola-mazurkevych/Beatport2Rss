namespace Beatport2Rss.Builder.Domain.Releases;

public sealed class ReleaseWithoutTracksException() : Exception("A release must contain at least one track.");
