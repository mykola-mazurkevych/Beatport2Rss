using Beatport2Rss.Common.Pagination.EntityFrameworkCore.Services;
using Beatport2Rss.Common.Pagination.Interfaces;

using Microsoft.Extensions.DependencyInjection;

namespace Beatport2Rss.Common.Pagination.EntityFrameworkCore;

public static class ServiceCollectionExtensions
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddPagination() =>
            services
                .AddSingleton<ICursorEncoder, CursorEncoder>()
                .AddSingleton<ICursorPageBuilder, CursorPageBuilder>();
    }
}
