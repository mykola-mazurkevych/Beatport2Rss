using Beatport2Rss.Api.Application.Options;
using Beatport2Rss.Common.Options;
using Beatport2Rss.SourceGenerator;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Beatport2Rss.Api.Application;

[GenerateRequireFeedBehaviors]
[GenerateRequireSubscriptionBehaviors]
[GenerateRequireTagBehaviors]
[GenerateRequireUserBehaviors]
[GenerateValidators]
public static partial class ServiceCollectionExtensions
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddApplication(IConfiguration configuration) =>
            services
                .ConfigureOptions(configuration)
                .AddMediator(options =>
                {
                    options.GenerateTypesAsInternal = true;
                    options.ServiceLifetime = ServiceLifetime.Transient;
                })
                .AddRequireUserBehaviors()
                .AddRequireFeedBehaviors()
                .AddRequireTagBehaviors()
                .AddRequireSubscriptionBehaviors()
                .AddRequireValidationBehaviors()
                .AddValidators();

        private IServiceCollection ConfigureOptions(IConfiguration configuration) =>
            services
                .ConfigureBeatport2RssOptions<EmailConfirmationOptions>(configuration)
                .ConfigureBeatport2RssOptions<PersistentSessionOptions>(configuration);
    }

    private static partial IServiceCollection AddRequireFeedBehaviors(this IServiceCollection services);
    private static partial IServiceCollection AddRequireSubscriptionBehaviors(this IServiceCollection services);
    private static partial IServiceCollection AddRequireTagBehaviors(this IServiceCollection services);
    private static partial IServiceCollection AddRequireUserBehaviors(this IServiceCollection services);
    private static partial IServiceCollection AddRequireValidationBehaviors(this IServiceCollection services);
    private static partial IServiceCollection AddValidators(this IServiceCollection services);
}
