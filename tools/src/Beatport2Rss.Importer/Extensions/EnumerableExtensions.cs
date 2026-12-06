namespace Beatport2Rss.Importer.Extensions;

internal static class EnumerableExtensions
{
    extension(IEnumerable<string> values)
    {
        public string JoinStrings(string separator = ", ") =>
            string.Join(separator, values);
    }
}