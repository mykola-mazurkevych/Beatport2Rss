namespace Beatport2Rss.Common.Options.Interfaces;

public interface IBeatport2RssOptions<TSelf>
    where TSelf : IBeatport2RssOptions<TSelf>
{
    static abstract bool ValidateOnStart { get; }
    static abstract IEnumerable<(Func<TSelf, bool> validate, string failureMessage)> Validations { get; }
}