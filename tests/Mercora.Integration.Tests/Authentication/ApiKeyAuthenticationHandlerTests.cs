using System.Security.Claims;
using System.Text.Encodings.Web;
using Mercora.Api.Authentication;
using Mercora.Integration.Tests.Fakes;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Shouldly;

namespace Mercora.Integration.Tests.Authentication;

public class ApiKeyAuthenticationHandlerTests
{
    private static ApiKeyAuthenticationHandler CreateHandler(FakeApiKeyValidator validator, HttpContext httpContext)
    {
        var optionsMonitor = new TestOptionsMonitor<AuthenticationSchemeOptions>(new AuthenticationSchemeOptions());
        var handler = new ApiKeyAuthenticationHandler(
            optionsMonitor,
            NullLoggerFactory.Instance,
            UrlEncoder.Default,
            validator);

        var scheme = new AuthenticationScheme(
            ApiKeyAuthenticationDefaults.AuthenticationScheme,
            null,
            typeof(ApiKeyAuthenticationHandler));

        handler.InitializeAsync(scheme, httpContext).GetAwaiter().GetResult();
        return handler;
    }

    [Fact]
    public async Task Returns_no_result_when_header_is_missing()
    {
        var validator = new FakeApiKeyValidator();
        var httpContext = new DefaultHttpContext();
        var handler = CreateHandler(validator, httpContext);

        var result = await handler.AuthenticateAsync();

        result.None.ShouldBeTrue();
    }

    [Fact]
    public async Task Returns_failure_when_api_key_is_invalid()
    {
        var validator = new FakeApiKeyValidator();
        var httpContext = new DefaultHttpContext();
        httpContext.Request.Headers[ApiKeyAuthenticationDefaults.HeaderName] = "wrong_key";
        var handler = CreateHandler(validator, httpContext);

        var result = await handler.AuthenticateAsync();

        result.Succeeded.ShouldBeFalse();
        result.Failure.ShouldNotBeNull();
    }

    [Fact]
    public async Task Returns_success_with_claims_when_api_key_is_valid()
    {
        var validator = new FakeApiKeyValidator();
        var httpContext = new DefaultHttpContext();
        httpContext.Request.Headers[ApiKeyAuthenticationDefaults.HeaderName] = "valid_key_123";
        var handler = CreateHandler(validator, httpContext);

        var result = await handler.AuthenticateAsync();

        result.Succeeded.ShouldBeTrue();
        result.Principal.ShouldNotBeNull();
        result.Principal.FindFirst(ClaimTypes.NameIdentifier)?.Value.ShouldBe(validator.ApiKeyId.ToString());
        result.Principal.FindFirst("organization_id")?.Value.ShouldBe(validator.OrganizationId.ToString());
        result.Principal.FindFirst(ClaimTypes.Name)?.Value.ShouldBe(validator.KeyName);
    }

    private sealed class TestOptionsMonitor<TOptions>(TOptions current) : IOptionsMonitor<TOptions>
    {
        public TOptions CurrentValue => current;
        public TOptions Get(string? name) => current;
        public IDisposable? OnChange(Action<TOptions, string?> listener) => null;
    }
}
