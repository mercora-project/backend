using Mercora.Api.Filters;
using Mercora.Api.Security;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Options;
using Shouldly;

namespace Mercora.Integration.Tests.Filters;

public class InternalApiKeyFilterTests
{
    [Fact]
    public async Task Returns_401_when_configured_key_is_empty()
    {
        var filter = new InternalApiKeyFilter(Options.Create(new InternalAuthOptions { ApiKey = "" }));
        var httpContext = new DefaultHttpContext();
        httpContext.Request.Headers[InternalAuthOptions.HeaderName] = "anything";
        var context = EndpointFilterInvocationContext.Create(httpContext);

        var result = await filter.InvokeAsync(context, _ => ValueTask.FromResult<object?>("ok"));

        result.ShouldBeOfType<ProblemHttpResult>()
            .StatusCode.ShouldBe(StatusCodes.Status401Unauthorized);
    }

    [Fact]
    public async Task Returns_401_when_header_is_missing()
    {
        var filter = new InternalApiKeyFilter(Options.Create(new InternalAuthOptions { ApiKey = "secret-internal-key" }));
        var httpContext = new DefaultHttpContext();
        var context = EndpointFilterInvocationContext.Create(httpContext);

        var result = await filter.InvokeAsync(context, _ => ValueTask.FromResult<object?>("ok"));

        result.ShouldBeOfType<ProblemHttpResult>()
            .StatusCode.ShouldBe(StatusCodes.Status401Unauthorized);
    }

    [Fact]
    public async Task Returns_401_when_header_does_not_match()
    {
        var filter = new InternalApiKeyFilter(Options.Create(new InternalAuthOptions { ApiKey = "secret-internal-key" }));
        var httpContext = new DefaultHttpContext();
        httpContext.Request.Headers[InternalAuthOptions.HeaderName] = "wrong-key";
        var context = EndpointFilterInvocationContext.Create(httpContext);

        var result = await filter.InvokeAsync(context, _ => ValueTask.FromResult<object?>("ok"));

        result.ShouldBeOfType<ProblemHttpResult>()
            .StatusCode.ShouldBe(StatusCodes.Status401Unauthorized);
    }

    [Fact]
    public async Task Invokes_next_when_header_matches()
    {
        var filter = new InternalApiKeyFilter(Options.Create(new InternalAuthOptions { ApiKey = "secret-internal-key" }));
        var httpContext = new DefaultHttpContext();
        httpContext.Request.Headers[InternalAuthOptions.HeaderName] = "secret-internal-key";
        var context = EndpointFilterInvocationContext.Create(httpContext);

        var result = await filter.InvokeAsync(context, _ => ValueTask.FromResult<object?>("allowed"));

        result.ShouldBe("allowed");
    }
}
