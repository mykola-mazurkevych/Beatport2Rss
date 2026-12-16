using System.Security.Cryptography;
using System.Text;

using Beatport2Rss.Api.Application.UseCases.Sessions.Commands;
using Beatport2Rss.Api.Constants;
using Beatport2Rss.Api.Extensions;
using Beatport2Rss.Common.FluentResults.Extensions;

using FluentResults;

using Mediator;

using Microsoft.AspNetCore.Mvc;

namespace Beatport2Rss.Api.Endpoints.Sessions.Handlers;

internal static class RecordSessionActivityEndpointHandler
{
    public static async Task<IResult> Handle(
        [FromServices] IMediator mediator,
        [FromServices] IConfiguration configuration,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var key = configuration["WebSessionActivityKey"];
        if (string.IsNullOrWhiteSpace(key))
        {
            return Results.Problem(statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        var supplied = context.Request.Headers[RequestHeaderNames.WebSessionActivityKey];
        if (supplied.Count != 1 || !CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(key), Encoding.UTF8.GetBytes(supplied.ToString())))
        {
            return Result.Forbidden("A Web service credential is required.").ToAspNetCoreResult(Results.NoContent, context);
        }

        var result = await mediator.Send(new RecordSessionActivityCommand(context.User.SessionId), cancellationToken);
        return result.ToAspNetCoreResult(Results.NoContent, context);
    }
}
