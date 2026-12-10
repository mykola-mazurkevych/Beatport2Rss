using Beatport2Rss.Builder.Application.UseCases.Feeds.Commands;
using Beatport2Rss.Builder.Jobs;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

using Moq;

using Quartz;

using Wolverine;

using Xunit;

namespace Beatport2Rss.Builder.Application.UnitTests.Jobs;

public sealed class BuildRssFeedDocumentsJobTests
{
    [Theory]
    [InlineData(0, "0 0 * * * ?", "0 55 * * * ?")]
    [InlineData(-1, "0 0 * * * ?", "0 55 * * * ?")]
    [InlineData(100, null, "0 55 * * * ?")]
    [InlineData(100, "", "0 55 * * * ?")]
    [InlineData(100, "61 0 * * * ?", "0 55 * * * ?")]
    [InlineData(100, "0 0 * * * ?", null)]
    [InlineData(100, "0 0 * * * ?", "")]
    [InlineData(100, "0 0 * * * ?", "not-a-cron")]
    public async Task AddJobs_ShouldRejectInvalidOptionsOnStartup(int retentionDays, string? buildCron, string? cleanupCron)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["BuilderJobOptions:BuildRssFeedJobCronSchedule"] = buildCron,
            ["BuilderJobOptions:DeleteStaleReleasesCronSchedule"] = cleanupCron,
            ["BuilderJobOptions:ReleasesRetentionInDays"] = retentionDays.ToString(System.Globalization.CultureInfo.InvariantCulture),
        }).Build();
        var services = new ServiceCollection();
        services.AddJobs(configuration);
        await using var provider = services.BuildServiceProvider();
        var validator = provider.GetRequiredService<IAsyncStartupValidator>();

        await Assert.ThrowsAsync<OptionsValidationException>(async () =>
            await validator.ValidateAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task AddJobs_ShouldScheduleAndDispatchBulkGeneration()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        const string cron = "0 0 * * * ?";
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["BuilderJobOptions:BuildRssFeedJobCronSchedule"] = cron,
            ["BuilderJobOptions:DeleteStaleReleasesCronSchedule"] = "0 55 * * * ?",
            ["BuilderJobOptions:ReleasesRetentionInDays"] = "100",
        }).Build();
        var bus = new Mock<IMessageBus>(MockBehavior.Strict);
        bus.Setup(value => value.InvokeAsync(It.IsAny<BuildRssFeedDocumentsCommand>(), cancellationToken, null))
            .Returns(Task.CompletedTask);
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(bus.Object);
        services.AddJobs(configuration);
        await using var provider = services.BuildServiceProvider();
        var scheduler = await provider.GetRequiredService<ISchedulerFactory>().GetScheduler(cancellationToken);
        try
        {
            var detail = await scheduler.GetJobDetail(new JobKey("BuildRssFeedDocumentsJob"), cancellationToken);
            Assert.NotNull(detail);
            var trigger = Assert.Single(await scheduler.GetTriggersOfJob(detail.Key, cancellationToken));
            Assert.Equal(cron, Assert.IsAssignableFrom<ICronTrigger>(trigger).CronExpressionString);
            var job = Assert.IsAssignableFrom<IJob>(ActivatorUtilities.CreateInstance(provider, detail.JobType.Type));

            await job.Execute(Mock.Of<IJobExecutionContext>(), cancellationToken);

            bus.Verify(value => value.InvokeAsync(It.IsAny<BuildRssFeedDocumentsCommand>(), cancellationToken, null), Times.Once);
        }
        finally
        {
            await scheduler.Shutdown(waitForJobsToComplete: true, cancellationToken);
        }
    }
}
