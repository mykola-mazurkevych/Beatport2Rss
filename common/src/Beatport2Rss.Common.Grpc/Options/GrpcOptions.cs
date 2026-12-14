namespace Beatport2Rss.Common.Grpc.Options;

public sealed record GrpcOptions
{
    public required Uri Address { get; init; }
    public required TimeSpan DefaultTimeout { get; init; }

    public Dictionary<string, TimeSpan> Timeouts { get; init; } = [];
}
