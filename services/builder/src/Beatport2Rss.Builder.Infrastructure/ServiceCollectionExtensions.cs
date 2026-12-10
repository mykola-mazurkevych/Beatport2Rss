#pragma warning disable CA1034 // Nested types should not be visible

using Beatport2Rss.Builder.Application;
using Beatport2Rss.Builder.Application.Interfaces.Persistence.Repositories;
using Beatport2Rss.Builder.Application.Interfaces.Services;
using Beatport2Rss.Builder.Infrastructure.Options;
using Beatport2Rss.Builder.Infrastructure.Persistence;
using Beatport2Rss.Builder.Infrastructure.Persistence.Repositories;
using Beatport2Rss.Builder.Infrastructure.Services;
using Beatport2Rss.Common.Beatport;
using Beatport2Rss.Common.EntityFrameworkCore;
using Beatport2Rss.Common.EntityFrameworkCore.Extensions;
using Beatport2Rss.Common.IntegrationEvents.Feeds;
using Beatport2Rss.Common.IntegrationEvents.Genres;
using Beatport2Rss.Common.IntegrationEvents.Releases;
using Beatport2Rss.Common.IntegrationEvents.Subscriptions;
using Beatport2Rss.Common.IntegrationEvents.Tags;
using Beatport2Rss.Common.IntegrationEvents.Users;
using Beatport2Rss.Common.Miscellaneous;
using Beatport2Rss.Common.Options;
using Beatport2Rss.Common.Scriban;
using Beatport2Rss.Common.Wolverine;
using Beatport2Rss.Common.Wolverine.Extensions;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Beatport2Rss.Builder.Infrastructure;

public static class ServiceCollectionExtensions
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddInfrastructure(IConfiguration configuration) =>
            services
                .ConfigureOptions(configuration)
                .AddBeatportClient(configuration)
                .AddMessaging(configuration)
                .AddMiscellaneous()
                .AddPersistence(configuration)
                .AddServices();

        public IServiceCollection AddMigrator(IConfiguration configuration) =>
            services
                .AddDbContext(configuration)
                .AddTransient(provider => provider.GetRequiredService<BuilderDbContext>().GetService<IMigrator>());

        private IServiceCollection AddDbContext(IConfiguration configuration) =>
            services
                .AddDbContext<BuilderDbContext>(builder => builder
                    .UseNpgsql(
                        configuration.GetConnectionString(nameof(BuilderDbContext)),
                        BuilderDbContext.Schema));

        private IServiceCollection AddMessaging(IConfiguration configuration) =>
            services
                .AddWolverine<BuilderDbContext, BuilderApplication>(
                    configuration,
                    configurePublisher: null,
                    configureListener: listener => listener
                        .ListensTo<FeedCreated>()
                        .ListensTo<FeedDeleted>()
                        .ListensTo<FeedSubscriptionCreated>()
                        .ListensTo<FeedSubscriptionDeleted>()
                        .ListensTo<FeedUpdated>()
                        .ListensTo<GenreCreated>()
                        .ListensTo<ReleaseCollected>()
                        .ListensTo<SubscriptionCreated>()
                        .ListensTo<SubscriptionTagCreated>()
                        .ListensTo<SubscriptionTagDeleted>()
                        .ListensTo<TagCreated>()
                        .ListensTo<TagDeleted>()
                        .ListensTo<TagUpdated>()
                        .ListensTo<UserCreated>()
                        .ListensTo<UserDeleted>());

        private IServiceCollection AddPersistence(IConfiguration configuration) =>
            services
                .AddDbContext(configuration)
                .AddUnitOfWork<BuilderDbContext>()
                .AddTransient(provider => provider.GetRequiredService<BuilderDbContext>().Feeds)
                .AddTransient(provider => provider.GetRequiredService<BuilderDbContext>().Genres)
                .AddTransient(provider => provider.GetRequiredService<BuilderDbContext>().Releases)
                .AddTransient(provider => provider.GetRequiredService<BuilderDbContext>().RssFeedDocuments)
                .AddTransient(provider => provider.GetRequiredService<BuilderDbContext>().Subscriptions)
                .AddTransient(provider => provider.GetRequiredService<BuilderDbContext>().Tags)
                .AddTransient(provider => provider.GetRequiredService<BuilderDbContext>().Users)
                .AddTransient(provider => provider.GetRequiredService<BuilderDbContext>().RssFeedDocumentQueryModels.AsNoTracking())
                .AddTransient<IFeedCommandRepository, FeedCommandRepository>()
                .AddTransient<IGenreCommandRepository, GenreCommandRepository>()
                .AddTransient<IReleaseCommandRepository, ReleaseCommandRepository>()
                .AddTransient<IRssFeedDocumentCommandRepository, RssFeedDocumentCommandRepository>()
                .AddTransient<IRssFeedDocumentQueryRepository, RssFeedDocumentQueryRepository>()
                .AddTransient<ISubscriptionCommandRepository, SubscriptionCommandRepository>()
                .AddTransient<ITagCommandRepository, TagCommandRepository>()
                .AddTransient<IUserCommandRepository, UserCommandRepository>();

        private IServiceCollection AddServices() =>
            services
                .AddTemplateLoader()
                .AddTransient<IRssFeedDocumentContentGenerator, RssFeedDocumentContentGenerator>();

        private IServiceCollection ConfigureOptions(IConfiguration configuration) =>
            services
                .ConfigureBeatport2RssOptions<RssFeedOptions>(configuration);
    }
}