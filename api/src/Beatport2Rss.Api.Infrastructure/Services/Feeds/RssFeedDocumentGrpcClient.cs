using Beatport2Rss.Api.Application.Interfaces.Services.Feeds;
using Beatport2Rss.Common.Domain.Common;
using Beatport2Rss.Common.Grpc.Extensions;
using Beatport2Rss.Common.Grpc.Interfaces;
using Beatport2Rss.Common.Grpc.Options;

using Microsoft.Extensions.Options;

using RssFeedService;

namespace Beatport2Rss.Api.Infrastructure.Services.Feeds;

internal sealed class RssFeedDocumentGrpcClient(
    GrpcRssFeedService.GrpcRssFeedServiceClient client,
    IOptionsMonitor<GrpcOptions> grpcOptions) :
    IRssFeedDocumentClient,
    IBeatport2RssGrpcClient
{
    public static string OptionName => nameof(RssFeedDocumentGrpcClient);

    public async Task<DateTimeOffset> GetGeneratedAtAsync(Slug slug, CancellationToken cancellationToken = default)
    {
        var request = new GetRssFeedRequest { Slug = slug.Value };
        var deadline = grpcOptions.Get(OptionName).GetDeadline(nameof(client.GetRssFeedGeneratedAtAsync));
        var response = await client.GetRssFeedGeneratedAtAsync(request, deadline: deadline, cancellationToken: cancellationToken);

        return response.GeneratedAt.ToDateTimeOffset();
    }

    public async Task<string> GetContentAsync(Slug slug, CancellationToken cancellationToken = default)
    {
        var request = new GetRssFeedRequest { Slug = slug.Value };
        var deadline = grpcOptions.Get(OptionName).GetDeadline(nameof(client.GetRssFeedContentAsync));
        var response = await client.GetRssFeedContentAsync(request, deadline: deadline, cancellationToken: cancellationToken);

        return response.Content;
    }
}
