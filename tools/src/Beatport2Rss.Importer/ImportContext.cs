using Beatport2Rss.Common.Domain.Users;

namespace Beatport2Rss.Importer;

internal sealed record ImportContext
{
    public required string LegacyDatabaseConnectionString { get; init; }

    public required Guid SourceUserId { get; init; }
    public required UserId DestinationUserId { get; init; }
}
