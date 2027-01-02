namespace Beatport2Rss.Common.Telemetry.Extensions;

public static class HttpRequestMessageExtensions
{
    internal static readonly HttpRequestOptionsKey<bool> EmailConfirmationRequest = new("Beatport2Rss.EmailConfirmationRequest");

    extension(HttpRequestMessage request)
    {
        public void MarkAsEmailConfirmationRequest() =>
            request.Options.Set(EmailConfirmationRequest, true);
    }
}
