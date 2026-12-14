namespace Beatport2Rss.Builder.Infrastructure.Extensions;

internal static class StringExtensions
{
    extension<T>(IEnumerable<T> values)
    {
        public string ToCsv() =>
            string.Join(separator: ", ", values);
    }
}
