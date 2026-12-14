using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Beatport2Rss.Common.EntityFrameworkCore.Extensions;

public static class EntityTypeBuilderExtensions
{
    private const string RowVersionPropertyName = "xmin";

    extension<TEntity>(EntityTypeBuilder<TEntity> entityTypeBuilder)
        where TEntity : class
    {
        public void HasRowVerion() =>
            entityTypeBuilder
                .Property<uint>(RowVersionPropertyName)
                .IsRowVersion();
    }
}
