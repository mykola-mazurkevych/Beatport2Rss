#pragma warning disable CA1711

using Beatport2Rss.Common.Testing;

using Xunit;

namespace Beatport2Rss.Api.Infrastructure.IntegrationTests;

[CollectionDefinition("PostgreSQL")]
public sealed class PostgresCollection : ICollectionFixture<PostgresFixture>;
