using Beatport2Rss.Api.Application;
using Beatport2Rss.Api.Application.Dtos.Tags;
using Beatport2Rss.Api.Application.UseCases.Feeds.Commands;
using Beatport2Rss.Api.Application.UseCases.Subscriptions.Commands;
using Beatport2Rss.Api.Application.UseCases.Tags.Commands;
using Beatport2Rss.Api.Infrastructure.Persistence;
using Beatport2Rss.Common.Domain.Common;
using Beatport2Rss.Common.EntityFrameworkCore.Persistence.Interfaces;
using Beatport2Rss.Common.IntegrationEvents;
using Beatport2Rss.Importer.Interfaces;

using FluentResults;

using Mediator;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

using Wolverine.EntityFrameworkCore;

using Xunit;

using ApiFeed = Beatport2Rss.Api.Domain.Feeds.Feed;
using ApiInfrastructure = Beatport2Rss.Api.Infrastructure.ServiceCollectionExtensions;

namespace Beatport2Rss.Importer.UnitTests;

public sealed class ServiceRegistrationTests
{
    [Fact]
    public async Task ImportersAndApiHandlersResolveWithApiOutbox()
    {
        var builder = CreateHostBuilder();
        builder.Services.AddApplication(builder.Configuration).Configure();
        ApiInfrastructure.AddImporterInfrastructure(builder.Services, builder.Configuration);
        using var host = builder.Build();
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;

        Assert.Equal(5, services.GetRequiredService<IEnumerable<IImporter>>().Count());
        Assert.NotNull(services.GetRequiredService<IApplication>());
        Assert.NotNull(services.GetRequiredService<ICommandHandler<CreateFeedCommand, Result<Slug>>>());
        Assert.NotNull(services.GetRequiredService<ICommandHandler<CreateTagCommand, Result<TagDto>>>());
        Assert.NotNull(services.GetRequiredService<ICommandHandler<CreateFeedSubscriptionCommand, Result>>());
        Assert.NotNull(services.GetRequiredService<ICommandHandler<CreateSubscriptionTagCommand, Result>>());
        Assert.NotNull(services.GetRequiredService<ICommandHandler<RequestSubscriptionCommand, Result>>());
        Assert.Equal("ApiDbContext", services.GetRequiredService<IUnitOfWork>().GetType().GenericTypeArguments[0].Name);
        Assert.Equal("ApiDbContext", services.GetRequiredService<IIntegrationEventOutbox>().GetType().GenericTypeArguments[0].Name);
    }

    [Fact]
    public async Task ImportScopesUseSeparateApiDbContexts()
    {
        var builder = CreateHostBuilder();
        builder.Services.AddApplication(builder.Configuration).Configure();
        ApiInfrastructure.AddImporterInfrastructure(builder.Services, builder.Configuration);
        using var host = builder.Build();
        await using var firstScope = host.Services.CreateAsyncScope();
        await using var secondScope = host.Services.CreateAsyncScope();

        var firstQuery = firstScope.ServiceProvider.GetRequiredService<IQueryable<ApiFeed>>();
        var secondQuery = secondScope.ServiceProvider.GetRequiredService<IQueryable<ApiFeed>>();
        var firstOutbox = firstScope.ServiceProvider.GetRequiredService<IDbContextOutbox<ApiDbContext>>();
        var secondOutbox = secondScope.ServiceProvider.GetRequiredService<IDbContextOutbox<ApiDbContext>>();

        Assert.NotSame(firstQuery.Provider, secondQuery.Provider);
        Assert.NotSame(firstOutbox, secondOutbox);
    }

    private static HostApplicationBuilder CreateHostBuilder()
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { DisableDefaults = true });
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:ApiDbContext"] = "Host=localhost;Database=api;Username=test;Password=test",
            ["RabbitMQOptions:HostName"] = "localhost",
            ["RabbitMQOptions:Port"] = "5672",
            ["RabbitMQOptions:UserName"] = "test",
            ["RabbitMQOptions:Password"] = "test",
            ["RabbitMQOptions:VirtualHost"] = "/",
            ["EmailConfirmationOptions:IsEnabled"] = "false",
            ["EmailConfirmationOptions:LifetimeInHours"] = "24",
            ["EmailConfirmationOptions:From"] = "test@example.com",
            ["EmailConfirmationOptions:Uri"] = "https://example.com/confirm-email",
            ["PersistentSessionOptions:IdleTimeoutInDays"] = "30",
            ["PersistentSessionOptions:AbsoluteLifetimeInDays"] = "90",
        });
        return builder;
    }
}
