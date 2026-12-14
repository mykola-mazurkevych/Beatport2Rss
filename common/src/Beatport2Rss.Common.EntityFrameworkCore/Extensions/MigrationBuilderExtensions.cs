using Beatport2Rss.Common.EntityFrameworkCore.Persistence.Interfaces;

using Microsoft.EntityFrameworkCore.Migrations;

namespace Beatport2Rss.Common.EntityFrameworkCore.Extensions;

public static class MigrationBuilderExtensions
{
    extension(MigrationBuilder migrationBuilder)
    {
        public void CreateView<TDbContext>(string viewName)
            where TDbContext : IBeatport2RssDbContext =>
            migrationBuilder.UpdateView<TDbContext>(viewName, version: 1);

        public void DropView<TDbContext>(string viewName)
            where TDbContext : IBeatport2RssDbContext =>
            migrationBuilder.UpdateView<TDbContext>(viewName, version: 0);

        public void UpdateView<TDbContext>(string viewName, int version)
            where TDbContext : IBeatport2RssDbContext
        {
            var dbContextType = typeof(TDbContext);
            var resourceNamespace =
                dbContextType.Namespace ??
                throw new InvalidOperationException("Db Context does not have a namespace");
            var resourceName = $"{resourceNamespace}.Views.{viewName}.v{version:00}.sql";

            using var stream =
                dbContextType.Assembly.GetManifestResourceStream(resourceName) ??
                throw new InvalidOperationException($"Cannot find embedded SQL script: {resourceName}");

            using var streamReader = new StreamReader(stream);
            migrationBuilder.Sql(streamReader.ReadToEnd());
        }
    }
}
