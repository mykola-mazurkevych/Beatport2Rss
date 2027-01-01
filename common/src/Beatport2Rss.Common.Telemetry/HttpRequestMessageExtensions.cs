namespace Beatport2Rss.Common.Telemetry;

public static class HttpRequestMessageExtensions
{
    internal static readonly HttpRequestOptionsKey<bool> EmailConfirmationRequest = new("Beatport2Rss.EmailConfirmationRequest");

    extension(HttpRequestMessage request)
    {
        public void MarkAsEmailConfirmationRequest()
        {
            ArgumentNullException.ThrowIfNull(request);
            request.Options.Set(EmailConfirmationRequest, true);
        }
    }
}
