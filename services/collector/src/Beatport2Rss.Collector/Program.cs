using Beatport2Rss.Collector.Application;
using Beatport2Rss.Collector.Infrastructure;
using Beatport2Rss.Collector.Jobs;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddHealthChecks();

builder.Services
    .AddApplication()
    .AddInfrastructure(builder.Configuration)
    .AddCollectorJobs(builder.Configuration);

var app = builder.Build();

app.MapHealthChecks("/health");

await app.RunAsync();
