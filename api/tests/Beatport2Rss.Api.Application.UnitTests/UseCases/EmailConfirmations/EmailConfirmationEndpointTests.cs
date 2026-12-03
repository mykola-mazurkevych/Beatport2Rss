using System.Security.Claims;
using System.Text;

using Asp.Versioning;

using Beatport2Rss.Api.Application.UseCases.EmailConfirmations.Commands;
using Beatport2Rss.Api.Endpoints.EmailConfirmations;
using Beatport2Rss.Api.Endpoints.EmailConfirmations.Handlers;
using Beatport2Rss.Api.Endpoints.EmailConfirmations.Requests;
using Beatport2Rss.Api.Domain.EmailConfirmations;
using Beatport2Rss.Api.Transformers;
using Beatport2Rss.Common.Domain.Users;
using Beatport2Rss.Common.FluentResults.Extensions;

using FluentResults;

using Mediator;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi;

using Moq;

using Xunit;

namespace Beatport2Rss.Api.Application.UnitTests.UseCases.EmailConfirmations;

public sealed class EmailConfirmationEndpointTests
{
    [Fact]
    public async Task OpenApi_ConfirmationResourceIsAnonymousWhilePostRequiresBearer()
    {
        var schemes = new Mock<IAuthenticationSchemeProvider>();
        schemes.Setup(value => value.GetAllSchemesAsync()).ReturnsAsync(
            [new AuthenticationScheme("Bearer", null, typeof(IAuthenticationHandler))]);
        var get = new OpenApiOperation();
        var put = new OpenApiOperation();
        var post = new OpenApiOperation();
        var delete = new OpenApiOperation();
        var otherGet = new OpenApiOperation();
        var document = new OpenApiDocument
        {
            Paths = new OpenApiPaths
            {
                [EmailConfirmationEndpoints.Route] = new OpenApiPathItem { Operations = new() { [HttpMethod.Post] = post } },
                [EmailConfirmationEndpoints.ResourceRoute] = new OpenApiPathItem { Operations = new() { [HttpMethod.Get] = get, [HttpMethod.Put] = put, [HttpMethod.Delete] = delete } },
                ["/users/{id}"] = new OpenApiPathItem { Operations = new() { [HttpMethod.Get] = otherGet } },
            },
        };

        await new BearerSecuritySchemeTransformer(schemes.Object).TransformAsync(document, null!, TestContext.Current.CancellationToken);

        Assert.True(get.Security is null or { Count: 0 });
        Assert.True(put.Security is null or { Count: 0 });
        Assert.Single(Assert.IsAssignableFrom<IList<OpenApiSecurityRequirement>>(post.Security));
        Assert.Single(Assert.IsAssignableFrom<IList<OpenApiSecurityRequirement>>(delete.Security));
        Assert.Single(Assert.IsAssignableFrom<IList<OpenApiSecurityRequirement>>(otherGet.Security));
    }

    [Fact]
    public async Task Post_RequiresAuthorization_WhileGetAndPutRemainAnonymous()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddAuthorization();
        builder.Services.AddApiVersioning();
        var authentication = new Mock<IAuthenticationService>(MockBehavior.Strict);
        authentication.Setup(value => value.AuthenticateAsync(It.IsAny<HttpContext>(), It.IsAny<string?>()))
            .ReturnsAsync(AuthenticateResult.NoResult());
        authentication.Setup(value => value.ChallengeAsync(It.IsAny<HttpContext>(), It.IsAny<string?>(), It.IsAny<AuthenticationProperties?>()))
            .Callback<HttpContext, string?, AuthenticationProperties?>((context, _, _) => context.Response.StatusCode = StatusCodes.Status401Unauthorized)
            .Returns(Task.CompletedTask);
        builder.Services.AddSingleton(authentication.Object);
        await using var app = builder.Build();
        var versionSet = app.NewApiVersionSet().HasApiVersion(new ApiVersion(1)).Build();
        app.BuildEmailConfirmationEndpoints(versionSet);
        var endpoints = ((IEndpointRouteBuilder)app).DataSources.SelectMany(source => source.Endpoints).ToArray();
        var post = Assert.Single(endpoints, endpoint => endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods.Contains("POST") == true);
        var get = Assert.Single(endpoints, endpoint => endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods.Contains("GET") == true);
        var put = Assert.Single(endpoints, endpoint => endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods.Contains("PUT") == true);

        Assert.Equal(EmailConfirmationEndpoints.Route + "/", Assert.IsType<RouteEndpoint>(post).RoutePattern.RawText);
        Assert.Equal(EmailConfirmationEndpoints.ResourceRoute, Assert.IsType<RouteEndpoint>(get).RoutePattern.RawText);
        Assert.Equal(EmailConfirmationEndpoints.ResourceRoute, Assert.IsType<RouteEndpoint>(put).RoutePattern.RawText);
        Assert.Null(post.Metadata.GetMetadata<IAllowAnonymous>());
        Assert.NotNull(post.Metadata.GetMetadata<IAuthorizeData>());
        Assert.NotNull(get.Metadata.GetMetadata<IAllowAnonymous>());
        Assert.NotNull(put.Metadata.GetMetadata<IAllowAnonymous>());

        var reachedHandler = false;
        var middleware = new AuthorizationMiddleware(_ =>
        {
            reachedHandler = true;
            return Task.CompletedTask;
        }, app.Services.GetRequiredService<IAuthorizationPolicyProvider>());
        var context = new DefaultHttpContext { RequestServices = app.Services };
        context.SetEndpoint(post);
        await middleware.Invoke(context);

        Assert.False(reachedHandler);
        Assert.Equal(StatusCodes.Status401Unauthorized, context.Response.StatusCode);
    }

    [Theory]
    [InlineData(true, StatusCodes.Status204NoContent)]
    [InlineData(false, StatusCodes.Status422UnprocessableEntity)]
    public async Task Put_MapsResults(bool confirmed, int statusCode)
    {
        var id = EmailConfirmationId.Create(Guid.NewGuid());
        var mediator = new Mock<IMediator>(MockBehavior.Strict);
        mediator.Setup(value => value.Send(new ConfirmEmailConfirmationCommand(id, confirmed), It.IsAny<CancellationToken>()))
            .ReturnsAsync(confirmed ? Result.Ok() : Result.Unprocessable("Email confirmation was not confirmed"));

        var result = await ConfirmEmailEndpointHandler.Handle(id, new ConfirmEmailRequest(confirmed),
            mediator.Object, new DefaultHttpContext(), TestContext.Current.CancellationToken);

        Assert.Equal(statusCode, Assert.IsAssignableFrom<IStatusCodeHttpResult>(result).StatusCode);
    }

    [Theory]
    [InlineData("{\"isConfirmed\":null}", true)]
    [InlineData("{\"isConfirmed\":\"true\"}", true)]
    [InlineData("null", true)]
    [InlineData("{", true)]
    [InlineData("", true)]
    [InlineData("{\"isConfirmed\":true}", false)]
    public async Task Put_InvalidBodyOrId_IsRejectedBeforeHandler(string body, bool validId)
    {
        var mediator = new Mock<IMediator>(MockBehavior.Strict);
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddAuthorization();
        builder.Services.AddApiVersioning();
        builder.Services.AddSingleton(mediator.Object);
        await using var app = builder.Build();
        var versionSet = app.NewApiVersionSet().HasApiVersion(new ApiVersion(1)).Build();
        app.BuildEmailConfirmationEndpoints(versionSet);
        var put = Assert.Single(
            ((IEndpointRouteBuilder)app).DataSources.SelectMany(source => source.Endpoints),
            endpoint => endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods.Contains("PUT") == true);
        var context = new DefaultHttpContext { RequestServices = app.Services };
        context.SetEndpoint(put);
        context.Request.Method = HttpMethods.Put;
        context.Request.RouteValues["id"] = validId ? Guid.NewGuid().ToString() : "invalid";
        context.Request.ContentType = "application/json";
        var bytes = Encoding.UTF8.GetBytes(body);
        context.Request.ContentLength = bytes.Length;
        context.Request.Body = new MemoryStream(bytes);
        context.Features.Set<IHttpRequestBodyDetectionFeature>(new RequestBodyDetectionFeature());
        context.Response.Body = new MemoryStream();

        await put.RequestDelegate!(context);

        Assert.Equal(StatusCodes.Status400BadRequest, context.Response.StatusCode);
        mediator.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Put_ExplicitTrue_ReachesCommand()
    {
        var id = EmailConfirmationId.Create(Guid.NewGuid());
        var mediator = new Mock<IMediator>(MockBehavior.Strict);
        mediator.Setup(value => value.Send(new ConfirmEmailConfirmationCommand(id, true), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Ok());
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddAuthorization();
        builder.Services.AddApiVersioning();
        builder.Services.AddSingleton(mediator.Object);
        await using var app = builder.Build();
        var versionSet = app.NewApiVersionSet().HasApiVersion(new ApiVersion(1)).Build();
        app.BuildEmailConfirmationEndpoints(versionSet);
        var put = Assert.Single(
            ((IEndpointRouteBuilder)app).DataSources.SelectMany(source => source.Endpoints),
            endpoint => endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods.Contains("PUT") == true);
        var context = new DefaultHttpContext { RequestServices = app.Services };
        context.SetEndpoint(put);
        context.Request.Method = HttpMethods.Put;
        context.Request.RouteValues["id"] = id.ToString();
        context.Request.ContentType = "application/json";
        var body = Encoding.UTF8.GetBytes("""{"isConfirmed":true}""");
        context.Request.ContentLength = body.Length;
        context.Request.Body = new MemoryStream(body);
        context.Features.Set<IHttpRequestBodyDetectionFeature>(new RequestBodyDetectionFeature());
        context.Response.Body = new MemoryStream();

        await put.RequestDelegate!(context);

        Assert.Equal(StatusCodes.Status204NoContent, context.Response.StatusCode);
        mediator.Verify(value => value.Send(new ConfirmEmailConfirmationCommand(id, true), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Put_MissingField_IsRejected()
    {
        var id = EmailConfirmationId.Create(Guid.NewGuid());
        var mediator = new Mock<IMediator>(MockBehavior.Strict);
        mediator.Setup(value => value.Send(new ConfirmEmailConfirmationCommand(id, false), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Unprocessable("Email confirmation was not confirmed"));
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddAuthorization();
        builder.Services.AddApiVersioning();
        builder.Services.AddSingleton(mediator.Object);
        await using var app = builder.Build();
        var versionSet = app.NewApiVersionSet().HasApiVersion(new ApiVersion(1)).Build();
        app.BuildEmailConfirmationEndpoints(versionSet);
        var put = Assert.Single(
            ((IEndpointRouteBuilder)app).DataSources.SelectMany(source => source.Endpoints),
            endpoint => endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods.Contains("PUT") == true);
        var context = new DefaultHttpContext { RequestServices = app.Services };
        context.SetEndpoint(put);
        context.Request.Method = HttpMethods.Put;
        context.Request.RouteValues["id"] = id.ToString();
        context.Request.ContentType = "application/json";
        var body = Encoding.UTF8.GetBytes("{}");
        context.Request.ContentLength = body.Length;
        context.Request.Body = new MemoryStream(body);
        context.Features.Set<IHttpRequestBodyDetectionFeature>(new RequestBodyDetectionFeature());
        context.Response.Body = new MemoryStream();

        await put.RequestDelegate!(context);

        Assert.Equal(StatusCodes.Status422UnprocessableEntity, context.Response.StatusCode);
        mediator.Verify(value => value.Send(new ConfirmEmailConfirmationCommand(id, false), It.IsAny<CancellationToken>()), Times.Once);
    }

    private sealed class RequestBodyDetectionFeature : IHttpRequestBodyDetectionFeature
    {
        public bool CanHaveBody => true;
    }

    [Fact]
    public async Task Post_UsesAuthenticatedCaller_NotRequestBody()
    {
        var callerId = Guid.NewGuid();
        var otherId = Guid.NewGuid();
        var principal = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, callerId.ToString())], "test"));
        var mediator = new Mock<IMediator>(MockBehavior.Strict);
        mediator.Setup(value => value.Send(It.IsAny<CreateEmailConfirmationCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Ok());
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddAuthorization();
        builder.Services.AddApiVersioning();
        builder.Services.AddSingleton(mediator.Object);
        await using var app = builder.Build();
        var versionSet = app.NewApiVersionSet().HasApiVersion(new ApiVersion(1)).Build();
        app.BuildEmailConfirmationEndpoints(versionSet);
        var post = Assert.Single(
            ((IEndpointRouteBuilder)app).DataSources.SelectMany(source => source.Endpoints),
            endpoint => endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods.Contains("POST") == true);
        var context = new DefaultHttpContext
        {
            RequestServices = app.Services,
            User = principal,
        };
        context.SetEndpoint(post);
        context.Request.Method = HttpMethods.Post;
        context.Request.Body = new MemoryStream(System.Text.Encoding.UTF8.GetBytes($$"""{"userId":"{{otherId}}"}"""));
        var middleware = new AuthorizationMiddleware(
            post.RequestDelegate!, app.Services.GetRequiredService<IAuthorizationPolicyProvider>());

        await middleware.Invoke(context);

        Assert.Equal(StatusCodes.Status202Accepted, context.Response.StatusCode);
        mediator.Verify(value => value.Send(
            It.Is<CreateEmailConfirmationCommand>(command => command.UserId == UserId.Create(callerId)),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData(true, StatusCodes.Status422UnprocessableEntity)]
    [InlineData(false, StatusCodes.Status404NotFound)]
    public async Task Post_MapsApplicationErrorsToProblemDetails(bool disabled, int statusCode)
    {
        var context = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString())], "test")),
        };
        var mediator = new Mock<IMediator>(MockBehavior.Strict);
        mediator.Setup(value => value.Send(It.IsAny<CreateEmailConfirmationCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(disabled
                ? Result.Unprocessable("Email confirmation delivery is disabled.")
                : Result.NotFound("User not found."));

        var result = await CreateEmailConfirmationEndpointHandler.Handle(
            mediator.Object, context, TestContext.Current.CancellationToken);

        Assert.Equal(statusCode, Assert.IsAssignableFrom<IStatusCodeHttpResult>(result).StatusCode);
        Assert.IsType<Microsoft.AspNetCore.Mvc.ProblemDetails>(Assert.IsAssignableFrom<IValueHttpResult>(result).Value);
    }
}
