namespace Beatport2Rss.Common.Wolverine.Options;

internal sealed record RabbitMQOptions
{
    public required string HostName { get; init; }
    public required int Port { get; init; }
    public required string UserName { get; init; }
    public required string Password { get; init; }
    public required string VirtualHost { get; init; }
}
