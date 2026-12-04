using System.Net.Mime;

using Beatport2Rss.Api.Extensions;
using Beatport2Rss.Common.FluentResults.Extensions;

using FluentResults;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

using Moq;

using Xunit;

namespace Beatport2Rss.Api.UnitTests;

public sealed class ResultMappingTests
{
    private static readonly string[] s_emailErrors = ["Required", "Invalid"];
    private static readonly string[] s_nameErrors = ["Required"];

    [Theory]
    [InlineData("not-found", StatusCodes.Status404NotFound)]
    [InlineData("conflict", StatusCodes.Status409Conflict)]
    [InlineData("forbidden", StatusCodes.Status403Forbidden)]
    [InlineData("unauthorized", StatusCodes.Status401Unauthorized)]
    [InlineData("unprocessable", StatusCodes.Status422UnprocessableEntity)]
    public void ExpectedError_MapsToProblemDetails(string errorType, int statusCode)
    {
        var result = errorType switch
        {
            "not-found" => Result.NotFound("message"),
            "conflict" => Result.Conflict("message"),
            "forbidden" => Result.Forbidden("message"),
            "unauthorized" => Result.Unauthorized("message"),
            "unprocessable" => Result.Unprocessable("message"),
            _ => throw new ArgumentOutOfRangeException(nameof(errorType))
        };
        var context = new DefaultHttpContext { TraceIdentifier = "trace-id" };

        var mapped = result.ToAspNetCoreResult(Results.NoContent, context);

        Assert.Equal(statusCode, Assert.IsAssignableFrom<IStatusCodeHttpResult>(mapped).StatusCode);
        Assert.Equal(MediaTypeNames.Application.ProblemJson, Assert.IsAssignableFrom<IContentTypeHttpResult>(mapped).ContentType);
        var problem = Assert.IsType<ProblemDetails>(Assert.IsAssignableFrom<IValueHttpResult>(mapped).Value);
        Assert.Equal("message", problem.Detail);
        Assert.Equal("trace-id", problem.Extensions["traceId"]);
    }

    [Fact]
    public void ValidationError_MapsFieldErrorsToValidationProblem()
    {
        var result = Result.Validation("Invalid", new Dictionary<string, object>
        {
            ["Email"] = s_emailErrors,
            ["Name"] = s_nameErrors
        });

        var mapped = result.ToAspNetCoreResult(Results.NoContent, new DefaultHttpContext());

        Assert.Equal(StatusCodes.Status400BadRequest, Assert.IsAssignableFrom<IStatusCodeHttpResult>(mapped).StatusCode);
        var problem = Assert.IsType<HttpValidationProblemDetails>(Assert.IsAssignableFrom<IValueHttpResult>(mapped).Value);
        Assert.Equal(s_emailErrors, problem.Errors["Email"]);
        Assert.Equal(s_nameErrors, problem.Errors["Name"]);
    }

    [Fact]
    public void NotModified_Returns304WithLastModifiedWithoutInvokingSuccess()
    {
        var lastModified = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
        var result = Result.NotModified().WithLastModified(lastModified);
        var context = new DefaultHttpContext();

        var mapped = result.ToAspNetCoreResult(() => throw new InvalidOperationException("Success must not be invoked."), context);

        Assert.Equal(StatusCodes.Status304NotModified, Assert.IsAssignableFrom<IStatusCodeHttpResult>(mapped).StatusCode);
        Assert.Equal(lastModified, context.Response.GetTypedHeaders().LastModified);
    }

    [Fact]
    public void UnknownError_LogsTypeAndTraceWithoutExposingErrorMessage()
    {
        var logger = new Mock<ILogger>();
        logger.Setup(value => value.IsEnabled(LogLevel.Error)).Returns(true);
        string? loggedMessage = null;
        logger.Setup(value => value.Log(
                LogLevel.Error,
                It.IsAny<EventId>(),
                It.IsAny<It.IsAnyType>(),
                It.IsAny<Exception?>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()))
            .Callback(new InvocationAction(invocation => loggedMessage = invocation.Arguments[2]?.ToString()));
        var loggerFactory = new Mock<ILoggerFactory>();
        loggerFactory.Setup(value => value.CreateLogger(It.IsAny<string>())).Returns(logger.Object);
        using var services = new ServiceCollection().AddSingleton(loggerFactory.Object).BuildServiceProvider();
        var context = new DefaultHttpContext { RequestServices = services, TraceIdentifier = "trace-id" };

        var mapped = Result.Fail("sensitive detail").ToAspNetCoreResult(Results.NoContent, context);

        Assert.Equal(StatusCodes.Status500InternalServerError, Assert.IsAssignableFrom<IStatusCodeHttpResult>(mapped).StatusCode);
        var problem = Assert.IsType<ProblemDetails>(Assert.IsAssignableFrom<IValueHttpResult>(mapped).Value);
        Assert.Equal("Unhandled error", problem.Detail);
        Assert.NotNull(loggedMessage);
        Assert.Contains("FluentResults.Error", loggedMessage, StringComparison.Ordinal);
        Assert.Contains("trace-id", loggedMessage, StringComparison.Ordinal);
        Assert.DoesNotContain("sensitive detail", loggedMessage, StringComparison.Ordinal);
    }
}
