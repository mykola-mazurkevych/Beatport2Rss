using Beatport2Rss.Common.Options.Interfaces;

using Quartz;

namespace Beatport2Rss.Builder.Jobs.Options;

internal sealed record BuilderJobOptions :
    IBeatport2RssOptions<BuilderJobOptions>
{
    public static bool ValidateOnStart => true;

    public static IEnumerable<(Func<BuilderJobOptions, bool> validate, string failureMessage)> Validations =>
    [
        (
            options => options.ReleasesRetentionInDays > 0,
            "release retention days should be a positive value"
        ),
        (
            options => CronExpression.TryParse(options.BuildRssFeedJobCronSchedule, out _),
            "build RSS feed job cron schedule is not valid"
        ),
        (
            options => CronExpression.TryParse(options.DeleteStaleReleasesCronSchedule, out _),
            "delete stale releases job cron schedule is not valid"
        )
    ];

    public required int ReleasesRetentionInDays { get; init; }

    public required string BuildRssFeedJobCronSchedule { get; init; }
    public required string DeleteStaleReleasesCronSchedule { get; init; }
}