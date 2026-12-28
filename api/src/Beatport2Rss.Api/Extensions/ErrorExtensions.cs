using System.Net;

using Beatport2Rss.Api.Constants;
using Beatport2Rss.Common.FluentResults.Errors;

using FluentResults;

namespace Beatport2Rss.Api.Extensions;

internal static class ErrorExtensions
{
    extension(IError error)
    {
        public IResult ToProblemDetails(HttpContext context) =>
            error switch
            {
                BadGatewayError badGateway => badGateway.ToAspNetCoreResult(context),
                ConflictError conflict => conflict.ToAspNetCoreResult(context),
                ForbiddenError forbidden => forbidden.ToAspNetCoreResult(context),
                NotFoundError notFound => notFound.ToAspNetCoreResult(context),
                UnauthorizedError unauthorized => unauthorized.ToAspNetCoreResult(context),
                UnprocessableError unprocessable => unprocessable.ToAspNetCoreResult(context),
                ValidationError validation => validation.ToAspNetCoreResult(context),
                _ => UnhandledError(error, context),
            };
    }

    extension(BadGatewayError badGateway)
    {
        private IResult ToAspNetCoreResult(HttpContext context) =>
            Results.Problem(
                detail: badGateway.Message,
                instance: context.Request.Path,
                statusCode: (int)HttpStatusCode.BadGateway,
                title: "Bad Gateway",
                type: "https://datatracker.ietf.org/doc/html/rfc9110#status.502",
                extensions: new Dictionary<string, object?> { { ResponseExtensionNames.TraceId, context.TraceIdentifier } });
    }

    extension(ConflictError conflict)
    {
        private IResult ToAspNetCoreResult(HttpContext context) =>
            Results.Problem(
                detail: conflict.Message,
                instance: context.Request.Path,
                statusCode: (int)HttpStatusCode.Conflict,
                title: "Conflict",
                type: "https://datatracker.ietf.org/doc/html/rfc9110#status.409",
                extensions: new Dictionary<string, object?> { { ResponseExtensionNames.TraceId, context.TraceIdentifier } });
    }

    extension(ForbiddenError forbidden)
    {
        private IResult ToAspNetCoreResult(HttpContext context) =>
            Results.Problem(
                detail: forbidden.Message,
                instance: context.Request.Path,
                statusCode: (int)HttpStatusCode.Forbidden,
                title: "Forbidden",
                type: "https://datatracker.ietf.org/doc/html/rfc9110#status.403",
                extensions: new Dictionary<string, object?> { { ResponseExtensionNames.TraceId, context.TraceIdentifier } });
    }

    extension(NotFoundError notFound)
    {
        private IResult ToAspNetCoreResult(HttpContext context) =>
            Results.Problem(
                detail: notFound.Message,
                instance: context.Request.Path,
                statusCode: (int)HttpStatusCode.NotFound,
                title: "Not Found",
                type: "https://datatracker.ietf.org/doc/html/rfc9110#status.404",
                extensions: new Dictionary<string, object?> { { ResponseExtensionNames.TraceId, context.TraceIdentifier } });
    }

    extension(UnauthorizedError unauthorized)
    {
        private IResult ToAspNetCoreResult(HttpContext context) =>
            Results.Problem(
                detail: unauthorized.Message,
                instance: context.Request.Path,
                statusCode: (int)HttpStatusCode.Unauthorized,
                title: "Unauthorized",
                type: "https://datatracker.ietf.org/doc/html/rfc9110#status.401",
                extensions: new Dictionary<string, object?> { { ResponseExtensionNames.TraceId, context.TraceIdentifier } });
    }

    extension(UnprocessableError unprocessable)
    {
        private IResult ToAspNetCoreResult(HttpContext context) =>
            Results.Problem(
                detail: unprocessable.Message,
                instance: context.Request.Path,
                statusCode: (int)HttpStatusCode.UnprocessableEntity,
                title: "Unprocessable Entity",
                type: "https://datatracker.ietf.org/doc/html/rfc9110#status.422",
                extensions: new Dictionary<string, object?> { { ResponseExtensionNames.TraceId, context.TraceIdentifier } });
    }

    extension(ValidationError validation)
    {
        private IResult ToAspNetCoreResult(HttpContext context) =>
            Results.ValidationProblem(
                errors: validation.Metadata.ToDictionary(kvp => kvp.Key, kvp => (string[])kvp.Value),
                detail: validation.Message,
                instance: context.Request.Path,
                statusCode: (int)HttpStatusCode.BadRequest,
                title: "Bad Request",
                type: "https://datatracker.ietf.org/doc/html/rfc9110#status.400",
                extensions: new Dictionary<string, object?> { { ResponseExtensionNames.TraceId, context.TraceIdentifier } });
    }

    private static IResult UnhandledError(IError error, HttpContext context)
    {
        var logger = context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(ErrorExtensions).FullName!);
        ErrorMappingLogger.UnhandledError(logger, error.GetType().FullName ?? error.GetType().Name, context.TraceIdentifier);
        return Results.Problem(
            detail: "Unhandled error",
            instance: context.Request.Path,
            statusCode: (int)HttpStatusCode.InternalServerError,
            title: "Internal Server Error",
            type: "https://datatracker.ietf.org/doc/html/rfc9110#status.500",
            extensions: new Dictionary<string, object?> { { ResponseExtensionNames.TraceId, context.TraceIdentifier } });
    }
}

internal static partial class ErrorMappingLogger
{
    [LoggerMessage(Level = LogLevel.Error, Message = "Unhandled result error of type {ErrorType}; trace ID: {TraceId}")]
    public static partial void UnhandledError(ILogger logger, string errorType, string traceId);
}
