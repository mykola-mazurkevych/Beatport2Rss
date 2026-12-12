using Beatport2Rss.Common.Options.Interfaces;

using Quartz;

namespace Beatport2Rss.Builder.Jobs.Options;

internal sealed record BuilderJobOptions :
    IBeatport2RssOptions<BuilderJobOptions>
{
    public required int ReleasesRetentionInDays { get; init; }

    public required string BuildRssFeedJobCronSchedule { get; init; }
    public required string DeleteStaleReleasesCronSchedule { get; init; }

    public static bool Validate(BuilderJobOptions options) =>
        options.ReleasesRetentionInDays > 0 &&
        CronExpression.TryParse(options.BuildRssFeedJobCronSchedule, out _) &&
        CronExpression.TryParse(options.DeleteStaleReleasesCronSchedule, out _);
}