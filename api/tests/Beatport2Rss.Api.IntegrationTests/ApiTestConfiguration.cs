using Microsoft.Extensions.Configuration;

namespace Beatport2Rss.Api.IntegrationTests;

internal static class ApiTestConfiguration
{
    public static IConfigurationBuilder CreateBuilder() =>
        new ConfigurationBuilder()
            .AddJsonFile("appsettings.json")
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:ApiDbContext"] = "Host=localhost;Database=test",
                ["RabbitMQOptions:HostName"] = "localhost",
                ["JwtOptions:Issuer"] = "test",
                ["ResendOptions:ApiToken"] = "test-token",
            });
}
