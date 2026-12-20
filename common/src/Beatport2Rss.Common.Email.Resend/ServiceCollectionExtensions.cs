using Beatport2Rss.Common.Email.Interfaces;
using Beatport2Rss.Common.Email.Resend.Interfaces;
using Beatport2Rss.Common.Email.Resend.Options;
using Beatport2Rss.Common.Email.Resend.Services;
using Beatport2Rss.Common.Options;
using Beatport2Rss.Common.Scriban;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

using Resend;

namespace Beatport2Rss.Common.Email.Resend;

public static class ServiceCollectionExtensions
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddResendEmail(IConfiguration configuration) =>
            services
                .ConfigureOptions(configuration)
                .AddResend()
                .AddTemplateLoader()
                .AddTransient<IEmailClient, ResendEmailClient>()
                .AddTransient<IEmailSender, EmailSender>()
                .AddTransient<IEmailTemplateLoader, EmailTemplateLoader>()
                .AddTransient<IEmailTemplateRenderer, EmailTemplateRenderer>();

        private IServiceCollection AddResend()
        {
            services
                .AddHttpClient<IResend, ResendClient>()
                .ConfigurePrimaryHttpMessageHandler(static () => new HttpClientHandler { AllowAutoRedirect = false })
                .RemoveAllLoggers();

            return services;
        }

        private IServiceCollection ConfigureOptions(IConfiguration configuration)
        {
            services
                .ConfigureBeatport2RssOptions<ResendOptions>(configuration)
                .AddOptions<ResendClientOptions>()
                .Configure<IOptions<ResendOptions>>(static (resendClientOptions, resendOptions) => resendClientOptions.ApiToken = resendOptions.Value.ApiToken);

            return services;
        }
    }
}
