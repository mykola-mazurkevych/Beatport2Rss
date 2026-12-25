// ReSharper disable UnusedNullableDirective

using Beatport2Rss.Common.Domain.Constants;

using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Beatport2Rss.Common.EntityFrameworkCore.Extensions;

public static class PropertyBuilderExtensions
{
    extension<TEnum>(PropertyBuilder<TEnum> builder)
        where TEnum : struct, Enum
    {
        public PropertyBuilder<TEnum> IsEnum() =>
            builder
                .HasConversion<EnumToStringConverter<TEnum>>()
                .HasMaxLength(MaxLengthConstants.Enum)
                .IsRequired();
    }

    //// extension<TEnum>(PropertyBuilder<TEnum?> builder)
    ////     where TEnum : struct, Enum
    //// {
    ////     public PropertyBuilder<TEnum?> IsEnum() =>
    ////         builder
    ////             .HasConversion<EnumToStringConverter<TEnum>>()
    ////             .HasMaxLength(MaxLengthConstants.Enum)
    ////             .IsRequired(required: false);
    //// }

    #nullable disable
    extension(PropertyBuilder<Uri> builder)
    {
        public PropertyBuilder<Uri> IsUri(bool required = true) =>
            builder
                .HasConversion<string>()
                .HasMaxLength(MaxLengthConstants.Uri)
                .IsRequired(required);
    }
    #nullable enable
}
