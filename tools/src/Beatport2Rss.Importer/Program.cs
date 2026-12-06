#pragma warning disable CA1303 // Do not pass literals as localized parameters

using Beatport2Rss.Importer;

using Microsoft.Extensions.DependencyInjection;

Console.WriteLine("############################################");
Console.WriteLine("#    Beatport2Rss: Legacy Data Importer    #");
Console.WriteLine("############################################");

await new ServiceCollection()
    .Configure()
    .BuildServiceProvider()
    .GetRequiredService<IApplication>()
    .RunAsync(args);