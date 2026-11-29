using Beatport2Rss.Builder.Infrastructure.Persistence.Migrations;

using Microsoft.EntityFrameworkCore.Migrations.Operations;

using Xunit;

namespace Beatport2Rss.Builder.Application.UnitTests.Persistence;

public sealed class ViewMigrationTests
{
    [Fact]
    public void AddedRssFeedDocumentView_ShouldLoadVersionedScripts()
    {
        var migration = new AddedRssFeedDocumentView();
        var up = Assert.IsType<SqlOperation>(Assert.Single(migration.UpOperations)).Sql;
        var down = Assert.IsType<SqlOperation>(Assert.Single(migration.DownOperations)).Sql;

        Assert.Contains("CREATE VIEW \"builder\".\"vwRssFeedDocuments\"", up, StringComparison.Ordinal);
        Assert.Contains("DROP VIEW IF EXISTS \"builder\".\"vwRssFeedDocuments\"", down, StringComparison.Ordinal);
    }
}
