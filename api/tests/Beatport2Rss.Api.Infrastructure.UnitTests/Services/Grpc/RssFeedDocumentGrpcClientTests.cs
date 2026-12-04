using Beatport2Rss.Api.Infrastructure.Services.Feeds;
using Beatport2Rss.Common.Beatport.Interfaces;
using Beatport2Rss.Common.BeatportTokenProvider;
using Beatport2Rss.Common.Domain.Common;
using Beatport2Rss.Common.Grpc;
using Beatport2Rss.Common.Grpc.Options;

using BeatportAccessTokenService;

using Google.Protobuf.WellKnownTypes;

using Grpc.Core;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

using RssFeedService;

using Xunit;

namespace Beatport2Rss.Api.Infrastructure.UnitTests.Services.Grpc;

public sealed class RssFeedDocumentGrpcClientTests
{
    [Fact]
    public async Task GrpcCalls_UseDefaultAndConfiguredMethodDeadlines()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["GrpcOptions:RssFeedDocumentGrpcClient:Address"] = "http://localhost:5002",
                ["GrpcOptions:RssFeedDocumentGrpcClient:DefaultTimeout"] = "00:00:10",
                ["GrpcOptions:RssFeedDocumentGrpcClient:Timeouts:GetRssFeedContentAsync"] = "00:00:30",
            })
            .Build();
        var services = new ServiceCollection();
        services.AddGrpcClient<GrpcRssFeedService.GrpcRssFeedServiceClient, RssFeedDocumentGrpcClient>(configuration);
        await using var provider = services.BuildServiceProvider();

        var callInvoker = new RecordingCallInvoker();
        var grpcClient = new GrpcRssFeedService.GrpcRssFeedServiceClient(callInvoker);
        var client = new RssFeedDocumentGrpcClient(
            grpcClient,
            provider.GetRequiredService<IOptionsMonitor<GrpcOptions>>());

        var cancellationToken = TestContext.Current.CancellationToken;
        var startedAt = DateTime.UtcNow;
        await client.GetGeneratedAtAsync(Slug.Create("test-feed"), cancellationToken);
        var generatedAtCallOptions = Assert.Single(callInvoker.CallOptions);
        Assert.Equal(cancellationToken, generatedAtCallOptions.CancellationToken);
        var generatedAtDeadline = generatedAtCallOptions.Deadline!.Value;
        Assert.InRange(generatedAtDeadline, startedAt.AddSeconds(9), DateTime.UtcNow.AddSeconds(11));

        startedAt = DateTime.UtcNow;
        await client.GetContentAsync(Slug.Create("test-feed"), cancellationToken);
        Assert.Equal(2, callInvoker.CallOptions.Count);
        Assert.Equal(cancellationToken, callInvoker.CallOptions[1].CancellationToken);
        Assert.InRange(callInvoker.CallOptions[1].Deadline!.Value, startedAt.AddSeconds(29), DateTime.UtcNow.AddSeconds(31));
    }

    [Fact]
    public async Task TokenProvider_UsesConfiguredTimeout()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["GrpcOptions:BeatportTokenProvider:Address"] = "http://localhost:5000",
                ["GrpcOptions:BeatportTokenProvider:DefaultTimeout"] = "00:05:00",
            })
            .Build();
        var callInvoker = new RecordingCallInvoker();
        var services = new ServiceCollection();
        services.AddBeatportTokenProvider(configuration);
        services.AddSingleton(new GrpcBeatportAccessTokenService.GrpcBeatportAccessTokenServiceClient(callInvoker));
        await using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredService<IBeatportTokenProvider>();
        var cancellationToken = TestContext.Current.CancellationToken;

        var startedAt = DateTime.UtcNow;
        var result = await client.ProvideAsync(cancellationToken);

        Assert.True(result.IsSuccess);
        var options = Assert.Single(callInvoker.CallOptions);
        Assert.Equal(cancellationToken, options.CancellationToken);
        Assert.InRange(options.Deadline!.Value, startedAt.AddSeconds(299), DateTime.UtcNow.AddSeconds(301));
    }

    [Theory]
    [InlineData("DefaultTimeout", "00:00:00")]
    [InlineData("Timeouts:GetRssFeedContentAsync", "-00:00:01")]
    public void AddGrpcClient_RejectsNonPositiveTimeout(string setting, string value)
    {
        var settings = new Dictionary<string, string?>
        {
            ["GrpcOptions:RssFeedDocumentGrpcClient:Address"] = "http://localhost:5002",
            ["GrpcOptions:RssFeedDocumentGrpcClient:DefaultTimeout"] = "00:00:10",
        };
        settings[$"GrpcOptions:RssFeedDocumentGrpcClient:{setting}"] = value;
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(settings)
            .Build();
        var services = new ServiceCollection();
        services.AddGrpcClient<GrpcRssFeedService.GrpcRssFeedServiceClient, RssFeedDocumentGrpcClient>(configuration);
        using var provider = services.BuildServiceProvider();

        var exception = Assert.Throws<OptionsValidationException>(() =>
            provider.GetRequiredService<IOptionsMonitor<GrpcOptions>>().Get(RssFeedDocumentGrpcClient.OptionName));

        Assert.Contains("timeouts must be greater than zero", exception.Message, StringComparison.Ordinal);
    }

    private sealed class RecordingCallInvoker : CallInvoker
    {
        public List<CallOptions> CallOptions { get; } = [];

        public override TResponse BlockingUnaryCall<TRequest, TResponse>(
            Method<TRequest, TResponse> method,
            string? host,
            CallOptions options,
            TRequest request) =>
            throw new NotSupportedException();

        public override AsyncUnaryCall<TResponse> AsyncUnaryCall<TRequest, TResponse>(
            Method<TRequest, TResponse> method,
            string? host,
            CallOptions options,
            TRequest request)
        {
            CallOptions.Add(options);
            object response = method.Name switch
            {
                "GetRssFeedGeneratedAt" => new GetRssFeedGeneratedAtResponse
                {
                    GeneratedAt = Timestamp.FromDateTime(DateTime.UtcNow),
                },
                "GetRssFeedContent" => new GetRssFeedContentResponse { Content = "<rss />" },
                "GetToken" => new GetTokenResponse { AccessToken = "test-token" },
                _ => throw new NotSupportedException($"Unexpected RPC method '{method.Name}'."),
            };

            return new AsyncUnaryCall<TResponse>(
                Task.FromResult((TResponse)response),
                Task.FromResult(new Metadata()),
                () => new Status(StatusCode.OK, string.Empty),
                () => [],
                static () => { });
        }

        public override AsyncServerStreamingCall<TResponse> AsyncServerStreamingCall<TRequest, TResponse>(
            Method<TRequest, TResponse> method,
            string? host,
            CallOptions options,
            TRequest request) =>
            throw new NotSupportedException();

        public override AsyncClientStreamingCall<TRequest, TResponse> AsyncClientStreamingCall<TRequest, TResponse>(
            Method<TRequest, TResponse> method,
            string? host,
            CallOptions options) =>
            throw new NotSupportedException();

        public override AsyncDuplexStreamingCall<TRequest, TResponse> AsyncDuplexStreamingCall<TRequest, TResponse>(
            Method<TRequest, TResponse> method,
            string? host,
            CallOptions options) =>
            throw new NotSupportedException();
    }
}
