namespace Beatport2Rss.Common.Options.Interfaces;

public interface IBeatport2RssOptions<in TSelf>
    where TSelf: IBeatport2RssOptions<TSelf>
{
    static abstract bool Validate(TSelf options);
}