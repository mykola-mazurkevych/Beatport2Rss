using System.Text;
using System.Text.Json;

using Beatport2Rss.Api.Application;
using Beatport2Rss.Api.Application.Interfaces.Persistence.Repositories;
using Beatport2Rss.Api.Application.Interfaces.Querying.Paging;
using Beatport2Rss.Api.Application.Interfaces.Querying.Search;
using Beatport2Rss.Api.Application.Interfaces.Services.Feeds;
using Beatport2Rss.Api.Application.Interfaces.Services.Misc;
using Beatport2Rss.Api.Application.Interfaces.Services.Security;
using Beatport2Rss.Api.Domain.Countries;
using Beatport2Rss.Api.Domain.UserPlans;
using Beatport2Rss.Api.Infrastructure.Constants;
using Beatport2Rss.Api.Infrastructure.Extensions;
using Beatport2Rss.Api.Infrastructure.Options;
using Beatport2Rss.Api.Infrastructure.Persistence;
using Beatport2Rss.Api.Infrastructure.Persistence.Repositories;
using Beatport2Rss.Api.Infrastructure.Persistence.Seeders;
using Beatport2Rss.Api.Infrastructure.Services.Feeds;
using Beatport2Rss.Api.Infrastructure.Services.Health;
using Beatport2Rss.Api.Infrastructure.Services.Misc;
using Beatport2Rss.Api.Infrastructure.Services.Querying.Paging;
using Beatport2Rss.Api.Infrastructure.Services.Querying.Search;
using Beatport2Rss.Api.Infrastructure.Services.Security;
using Beatport2Rss.Common.Beatport;
using Beatport2Rss.Common.BeatportTokenProvider;
using Beatport2Rss.Common.Email.Resend;
using Beatport2Rss.Common.EntityFrameworkCore.Extensions;
using Beatport2Rss.Common.Grpc;
using Beatport2Rss.Common.IntegrationEvents.EmailConfirmations;
using Beatport2Rss.Common.IntegrationEvents.Feeds;
using Beatport2Rss.Common.IntegrationEvents.Subscriptions;
using Beatport2Rss.Common.IntegrationEvents.Tags;
using Beatport2Rss.Common.IntegrationEvents.Users;
using Beatport2Rss.Common.Miscellaneous;
using Beatport2Rss.Common.Options;
using Beatport2Rss.Common.Wolverine;
using Beatport2Rss.Common.Wolverine.Extensions;

using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;

using RssFeedService;

using Slugify;

namespace Beatport2Rss.Api.Infrastructure;

public static class ServiceCollectionExtensions
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddInfrastructure(IConfiguration configuration) =>
            services
                .ConfigureHttpJsonOptions(static options => options.SerializerOptions.Configure())
                .ConfigureOptions(configuration)
                .AddBeatportServices(configuration)
                .AddHealthServices()
                .AddHttpClient()
                .AddJwtAuthentication(configuration.GetRequiredSection(nameof(JwtOptions)).Get<JwtOptions>()!)
                .AddMiscellaneous()
                .AddPaging()
                .AddPersistence(configuration)
                .AddResendEmail(configuration)
                .AddRssFeedDocumentClient(configuration)
                .AddSearch()
                .AddServices()
                .AddWolverine<ApiDbContext, ApiApplication>(
                    configuration,
                    configurePublisher: options => options
                        .Publishes<EmailConfirmationCreated>()
                        .Publishes<EmailConfirmed>()
                        .Publishes<FeedCreated>()
                        .Publishes<FeedDeleted>()
                        .Publishes<FeedSubscriptionCreated>()
                        .Publishes<FeedSubscriptionDeleted>()
                        .Publishes<FeedUpdated>()
                        .Publishes<SubscriptionRequested>()
                        .Publishes<SubscriptionTagCreated>()
                        .Publishes<SubscriptionTagDeleted>()
                        .Publishes<TagCreated>()
                        .Publishes<TagDeleted>()
                        .Publishes<TagUpdated>()
                        .Publishes<UserCreated>()
                        .Publishes<UserDeleted>(),
                    configureListener: listener => listener
                        .ListensTo<SubscriptionCreated>()
                        .ListensTo<UserCreated>()
                        .ListensTo<EmailConfirmationCreated>()
                        .ListensTo<EmailConfirmed>(),
                    configureRetries: options =>
                        options.Retries<DbUpdateConcurrencyException>())
                .AddSecurityServices();

        public IServiceCollection AddMigrator(IConfiguration configuration) =>
            services
                .AddDbContext(configuration)
                .AddTransient(provider => provider.GetRequiredService<ApiDbContext>().GetService<IMigrator>());

        public IServiceCollection AddImporterInfrastructure(IConfiguration configuration) =>
            services
                .AddMiscellaneous()
                .AddServices()
                .AddPersistence(configuration)
                .AddTransient(provider => provider.GetRequiredService<ApiDbContext>().Feeds.AsNoTracking())
                .AddTransient(provider => provider.GetRequiredService<ApiDbContext>().Subscriptions.AsNoTracking())
                .AddTransient(provider => provider.GetRequiredService<ApiDbContext>().Tags.AsNoTracking())
                .AddTransient(provider => provider.GetRequiredService<ApiDbContext>().Users.AsNoTracking())
                .AddWolverine<ApiDbContext, ApiApplication>(
                    configuration,
                    configurePublisher: options => options
                        .Publishes<FeedCreated>()
                        .Publishes<FeedSubscriptionCreated>()
                        .Publishes<SubscriptionRequested>()
                        .Publishes<SubscriptionTagCreated>()
                        .Publishes<TagCreated>());

        private IServiceCollection AddBeatportServices(IConfiguration configuration) =>
            services
                .AddBeatportTokenProvider(configuration)
                .AddBeatportClient(configuration)
                .AddSingleton<ISubscriptionSearchCursorProtector, SubscriptionSearchCursorProtector>();

        private IServiceCollection AddDbContext(IConfiguration configuration) =>
            services
                .AddDbContext<ApiDbContext>(builder => builder
                    .UseNpgsql(
                        configuration.GetConnectionString(nameof(ApiDbContext)),
                        ApiDbContext.Schema)
                    .UseSeeding((dbContext, _) =>
                    {
                        CountriesSeeder.Seed(dbContext.Set<Country>());
                        UserPlansSeeder.Seed(dbContext.Set<UserPlan>());
                        dbContext.SaveChanges();
                    })
                    .UseAsyncSeeding(async (dbContext, _, cancellationToken) =>
                    {
                        await CountriesSeeder.SeedAsync(dbContext.Set<Country>(), cancellationToken);
                        await UserPlansSeeder.SeedAsync(dbContext.Set<UserPlan>(), cancellationToken);
                        await dbContext.SaveChangesAsync(cancellationToken);
                    }));

        private IServiceCollection AddHealthServices()
        {
            services
                .AddHealthChecks()
                .AddCheck<DatabaseHealthCheck>(HealthCheckNames.Database);

            return services;
        }

        private IServiceCollection AddRssFeedDocumentClient(IConfiguration configuration) =>
            services
                .AddGrpcClient<GrpcRssFeedService.GrpcRssFeedServiceClient, RssFeedDocumentGrpcClient>(configuration)
                .AddTransient<IRssFeedDocumentClient, RssFeedDocumentGrpcClient>();

        private IServiceCollection AddJwtAuthentication(JwtOptions jwtOptions)
        {
            services
                .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
                .AddJwtBearer(ConfigureBearer)
                .AddJwtBearer(
                    JwtOptions.RefreshScheme,
                    options =>
                    {
                        ConfigureBearer(options);
                        options.TokenValidationParameters.LifetimeValidator = (start, end, _, _) => start <= end && start <= DateTime.UtcNow;
                    });

            services.AddAuthorization();

            return services;

            void ConfigureBearer(JwtBearerOptions options)
            {
                options.Events.OnAuthenticationFailed = JwtEvents.OnAuthenticationFailed;
                options.Events.OnTokenValidated = JwtEvents.OnTokenValidated;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = jwtOptions.Issuer,
                    ValidateAudience = true,
                    ValidAudience = jwtOptions.Audience,
                    ValidateLifetime = true,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtOptions.SigningKey)),
                };
            }
        }

        private IServiceCollection AddServices() =>
            services
                .AddSingleton<ISlugGenerator, SlugGenerator>()
                .AddSingleton<ISlugHelper, SlugHelper>();

        private IServiceCollection AddPaging() =>
            services
                .AddSingleton<ICursorEncoder, CursorEncoder>()
                .AddSingleton<IPageBuilder, PageBuilder>();

        private IServiceCollection AddSearch() =>
            services.AddSingleton<ISearchBuilder, PostgreSqlSearchBuilder>();

        private IServiceCollection AddPersistence(IConfiguration configuration) =>
            services
                .AddDbContext(configuration)
                .AddTransient(provider => provider.GetRequiredService<ApiDbContext>().EmailConfirmationQueryModels.AsNoTracking())
                .AddTransient(provider => provider.GetRequiredService<ApiDbContext>().EmailConfirmations)
                .AddTransient(provider => provider.GetRequiredService<ApiDbContext>().FeedQueryModels.AsNoTracking())
                .AddTransient(provider => provider.GetRequiredService<ApiDbContext>().Feeds)
                .AddTransient(provider => provider.GetRequiredService<ApiDbContext>().SessionQueryModels.AsNoTracking())
                .AddTransient(provider => provider.GetRequiredService<ApiDbContext>().Sessions)
                .AddTransient(provider => provider.GetRequiredService<ApiDbContext>().SubscriptionQueryModels.AsNoTracking())
                .AddTransient(provider => provider.GetRequiredService<ApiDbContext>().Subscriptions)
                .AddTransient(provider => provider.GetRequiredService<ApiDbContext>().SubscriptionTagQueryModels.AsNoTracking())
                .AddTransient(provider => provider.GetRequiredService<ApiDbContext>().TagQueryModels.AsNoTracking())
                .AddTransient(provider => provider.GetRequiredService<ApiDbContext>().Tags)
                .AddTransient(provider => provider.GetRequiredService<ApiDbContext>().UserPlanQueryModels.AsNoTracking())
                .AddTransient(provider => provider.GetRequiredService<ApiDbContext>().UserQueryModels.AsNoTracking())
                .AddTransient(provider => provider.GetRequiredService<ApiDbContext>().Users)
                .AddTransient<IEmailConfirmationCommandRepository, EmailConfirmationCommandRepository>()
                .AddTransient<IEmailConfirmationQueryRepository, EmailConfirmationQueryRepository>()
                .AddTransient<IFeedCommandRepository, FeedCommandRepository>()
                .AddTransient<IFeedQueryRepository, FeedQueryRepository>()
                .AddTransient<ISessionCommandRepository, SessionCommandRepository>()
                .AddTransient<ISessionQueryRepository, SessionQueryRepository>()
                .AddTransient<ISubscriptionCommandRepository, SubscriptionCommandRepository>()
                .AddTransient<ISubscriptionQueryRepository, SubscriptionQueryRepository>()
                .AddTransient<ITagCommandRepository, TagCommandRepository>()
                .AddTransient<ITagQueryRepository, TagQueryRepository>()
                .AddTransient<IUserCommandRepository, UserCommandRepository>()
                .AddTransient<IUserPlanQueryRepository, UserPlanQueryRepository>()
                .AddTransient<IUserQueryRepository, UserQueryRepository>();

        private IServiceCollection AddSecurityServices() =>
            services
                .AddSingleton<IAccessTokenService, JwtService>()
                .AddSingleton<IPasswordHasher, BCryptPasswordHasher>()
                .AddSingleton<IRefreshTokenService, RefreshTokenService>();

        private IServiceCollection ConfigureOptions(IConfiguration configuration) =>
            services
                .Configure<JsonSerializerOptions>(static options => options.Configure())
                .Configure<JwtOptions>(options => configuration.GetSection(nameof(JwtOptions)).Bind(options))
                .ConfigureBeatport2RssOptions<RefreshTokenOptions>(configuration);
    }
}
