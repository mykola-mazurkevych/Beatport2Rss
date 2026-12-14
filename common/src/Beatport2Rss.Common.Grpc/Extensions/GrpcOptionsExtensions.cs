using Beatport2Rss.Common.Grpc.Options;

namespace Beatport2Rss.Common.Grpc.Extensions;

public static class GrpcOptionsExtensions
{
    extension(GrpcOptions grpcOptions)
    {
        public DateTime GetDeadline(string methodName) =>
            DateTime.UtcNow.Add(grpcOptions.Timeouts.GetValueOrDefault(methodName, grpcOptions.DefaultTimeout));
    }
}
