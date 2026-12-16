using System.Security.Cryptography;
using System.Text;

using Beatport2Rss.Api.Constants;
using Beatport2Rss.Api.Extensions;
using Beatport2Rss.Common.FluentResults.Extensions;

using FluentResults;

namespace Beatport2Rss.Api.Endpoints.Sessions.Filters;

internal sealed class RequireWebSessionActivityKeyFilter(IConfiguration configuration) : IEndpointFilter
{
    public ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var key = configuration["WebSessionActivityKey"];
        if (string.IsNullOrWhiteSpace(key))
        {
            return ValueTask.FromResult<object?>(Results.Problem(statusCode: StatusCodes.Status503ServiceUnavailable));
        }

        var supplied = context.HttpContext.Request.Headers[RequestHeaderNames.WebSessionActivityKey];
        if (supplied.Count != 1 || !CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(key), Encoding.UTF8.GetBytes(supplied.ToString())))
        {
            var error = Result.Forbidden("A Web service credential is required.")
                .ToAspNetCoreResult(Results.NoContent, context.HttpContext);
            return ValueTask.FromResult<object?>(error);
        }

        return next(context);
    }
}
