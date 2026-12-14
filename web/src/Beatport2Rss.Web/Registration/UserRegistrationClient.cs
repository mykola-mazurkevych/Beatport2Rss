using System.Net;

namespace Beatport2Rss.Web.Registration;

internal enum RegistrationResult
{
    Created,
    EmailAlreadyExists,
    InvalidInput,
    Unavailable,
}

internal sealed class UserRegistrationClient(
    HttpClient httpClient,
    ILogger<UserRegistrationClient> logger)
{
    public async Task<RegistrationResult> RegisterAsync(
        UserRegistrationRequest registration,
        CancellationToken cancellationToken = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "users");
        request.Headers.Add("Api-Version", "1.0");
        request.Content = JsonContent.Create(registration);

        try
        {
            using var response = await httpClient.SendAsync(request, cancellationToken);
            return response.StatusCode switch
            {
                HttpStatusCode.Created => RegistrationResult.Created,
                HttpStatusCode.Conflict => RegistrationResult.EmailAlreadyExists,
                HttpStatusCode.BadRequest => RegistrationResult.InvalidInput,
                _ => LogUnavailableResponse(response.StatusCode),
            };
        }
        catch (HttpRequestException exception)
        {
            RegistrationLog.RequestFailed(logger, exception);
            return RegistrationResult.Unavailable;
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            RegistrationLog.RequestFailed(logger, exception);
            return RegistrationResult.Unavailable;
        }
    }

    private RegistrationResult LogUnavailableResponse(HttpStatusCode statusCode)
    {
        RegistrationLog.UnexpectedStatus(logger, (int)statusCode);
        return RegistrationResult.Unavailable;
    }
}

internal sealed record UserRegistrationRequest(
    string EmailAddress,
    string Password,
    string FirstName,
    string LastName,
    string? CountryCode);

internal static partial class RegistrationLog
{
    [LoggerMessage(Level = LogLevel.Warning, Message = "User registration API request failed.")]
    public static partial void RequestFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "User registration API returned unexpected status code {StatusCode}.")]
    public static partial void UnexpectedStatus(ILogger logger, int statusCode);
}
