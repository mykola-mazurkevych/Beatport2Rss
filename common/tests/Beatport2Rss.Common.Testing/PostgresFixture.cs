// ReSharper disable once ClassNeverInstantiated.Global

using Testcontainers.PostgreSql;

using Xunit;

namespace Beatport2Rss.Common.Testing;

public sealed class PostgresFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:19.0").Build();

    public string ConnectionString => _container.GetConnectionString();

    public async ValueTask InitializeAsync() => await _container.StartAsync();

    public async ValueTask DisposeAsync() => await _container.DisposeAsync();
}
