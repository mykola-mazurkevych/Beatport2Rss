#pragma warning disable CA1303 // Do not pass literals as localized parameters

using System.Reflection;

using Beatport2Rss.Api.Application;
using Beatport2Rss.Importer;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

Console.WriteLine("############################################");
Console.WriteLine("#    Beatport2Rss: Legacy Data Importer    #");
Console.WriteLine("############################################");

var builder = Host.CreateApplicationBuilder(args);
builder.Configuration
    .AddUserSecrets(Assembly.GetExecutingAssembly(), optional: true)
    .AddEnvironmentVariables();
builder.Services
    .AddApplication(builder.Configuration)
    .Configure();
Beatport2Rss.Api.Infrastructure.ServiceCollectionExtensions.AddImporterInfrastructure(
    builder.Services,
    builder.Configuration);

using var host = builder.Build();
await host.StartAsync();
try
{
    await using var scope = host.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<IApplication>().RunAsync(args);
}
finally
{
    await host.StopAsync();
}
