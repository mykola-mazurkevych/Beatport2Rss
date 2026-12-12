#pragma warning disable CA1034 // Nested types should not be visible

using Beatport2Rss.Builder.Jobs.Jobs;
using Beatport2Rss.Builder.Jobs.Options;
using Beatport2Rss.Common.Options;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

using Quartz;

namespace Beatport2Rss.Builder.Jobs;

public static class ServiceCollectionExtensions
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddJobs(IConfiguration configuration) =>
            services
                .ConfigureOptions(configuration)
                .AddQuartz(configurator =>
                {
                    var deleteStaleReleasesJobKey = new JobKey(nameof(DeleteStaleReleasesJob));
                    configurator
                        .AddJob<DeleteStaleReleasesJob>(job => job.WithIdentity(deleteStaleReleasesJobKey))
                        .AddTrigger((provider, trigger) =>
                        {
                            var options = provider.GetRequiredService<IOptions<BuilderJobOptions>>().Value;
                            trigger.ForJob(deleteStaleReleasesJobKey).WithCronSchedule(options.DeleteStaleReleasesCronSchedule);
                        });

                    var buildRssFeedDocumentsJobKey = new JobKey(nameof(BuildRssFeedDocumentsJob));
                    configurator
                        .AddJob<BuildRssFeedDocumentsJob>(job => job.WithIdentity(buildRssFeedDocumentsJobKey))
                        .AddTrigger((provider, trigger) =>
                        {
                            var options = provider.GetRequiredService<IOptions<BuilderJobOptions>>().Value;
                            trigger.ForJob(buildRssFeedDocumentsJobKey).WithCronSchedule(options.BuildRssFeedJobCronSchedule);
                        });
                })
                .AddQuartzHostedService(options => options.WaitForJobsToComplete = true);

        private IServiceCollection ConfigureOptions(IConfiguration configuration) =>
            services
                .ConfigureBeatport2RssOptions<BuilderJobOptions>(configuration);
    }
}