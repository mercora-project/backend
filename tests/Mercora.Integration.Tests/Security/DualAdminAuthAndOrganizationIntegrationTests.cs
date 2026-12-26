using System.Security.Claims;
using System.Text;
using System.Text.Encodings.Web;
using Mercora.Api.Authentication;
using Mercora.Api.Security;
using Mercora.Application.Organizations;
using Mercora.Domain.Entities;
using Mercora.Domain.Enums;
using Mercora.Infrastructure.Health;
using Mercora.Infrastructure.Persistence;
using Mercora.Infrastructure.Persistence.Repositories;
using Mercora.Infrastructure.Search;
using Mercora.Infrastructure.Security;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Shouldly;

namespace Mercora.Integration.Tests.Security;

public class DualAdminAuthAndOrganizationIntegrationTests
{
    private const string ConnectionString = "Host=localhost;Database=mercora;Username=mercora;Password=mercora_dev_password;";

    [Fact]
    public async Task InternalKeyAuthenticationHandler_returns_no_result_fail_and_admin_success()
    {
        var monitor = new StaticOptionsMonitor<AuthenticationSchemeOptions>(new AuthenticationSchemeOptions());
        var internalOpts = Options.Create(new InternalAuthOptions { ApiKey = "prod-secret-xyz" });
        var scheme = new AuthenticationScheme(InternalKeyAuthenticationDefaults.AuthenticationScheme, null, typeof(InternalKeyAuthenticationHandler));

        var noHeaderCtx = new DefaultHttpContext();
        var noHeaderHandler = new InternalKeyAuthenticationHandler(monitor, NullLoggerFactory.Instance, UrlEncoder.Default, internalOpts);
        await noHeaderHandler.InitializeAsync(scheme, noHeaderCtx);
        var noHeaderResult = await noHeaderHandler.AuthenticateAsync();
        noHeaderResult.None.ShouldBeTrue();

        var badKeyCtx = new DefaultHttpContext();
        badKeyCtx.Request.Headers[InternalAuthOptions.HeaderName] = "wrong";
        var badKeyHandler = new InternalKeyAuthenticationHandler(monitor, NullLoggerFactory.Instance, UrlEncoder.Default, internalOpts);
        await badKeyHandler.InitializeAsync(scheme, badKeyCtx);
        var badKeyResult = await badKeyHandler.AuthenticateAsync();
        badKeyResult.Succeeded.ShouldBeFalse();

        var okCtx = new DefaultHttpContext();
        okCtx.Request.Headers[InternalAuthOptions.HeaderName] = "prod-secret-xyz";
        var okHandler = new InternalKeyAuthenticationHandler(monitor, NullLoggerFactory.Instance, UrlEncoder.Default, internalOpts);
        await okHandler.InitializeAsync(scheme, okCtx);
        var okResult = await okHandler.AuthenticateAsync();
        okResult.Succeeded.ShouldBeTrue();
        okResult.Principal!.FindFirstValue(ClaimTypes.Role).ShouldBe(UserRole.Admin.ToString());
        okResult.Principal!.FindFirstValue("auth_type").ShouldBe("internal_key");
    }

    [Fact]
    public async Task AdminAccess_policy_allows_admin_jwt_and_internal_key_and_denies_owner_and_member()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddAuthorization(options =>
        {
            options.AddPolicy("AdminAccess", policy =>
            {
                policy.AddAuthenticationSchemes(
                    JwtBearerDefaults.AuthenticationScheme,
                    InternalKeyAuthenticationDefaults.AuthenticationScheme);
                policy.RequireRole(UserRole.Admin.ToString());
            });
        });

        await using var sp = services.BuildServiceProvider();
        var authService = sp.GetRequiredService<IAuthorizationService>();

        var jwtOptions = new JwtOptions
        {
            Secret = "9f8c2a4d6e1b3c5f7a9d0e2f4a6b8c0d1e3f5a7b9c1d3e5f7a9b0c2d4e6f8a0b",
            Issuer = "Mercora",
            Audience = "Mercora",
            ExpirationInMinutes = 60
        };
        var tokenProvider = new JwtTokenProvider(Options.Create(jwtOptions));
        var tokenHandler = new JsonWebTokenHandler();
        var validationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwtOptions.Issuer,
            ValidAudience = jwtOptions.Audience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtOptions.Secret))
        };

        var now = new DateTimeOffset(2026, 12, 27, 0, 0, 0, TimeSpan.Zero);
        var orgId = Guid.NewGuid();

        var adminUser = User.Create("admin@mercora.io", "Admin", "hash", now).Value;
        adminUser.AssignToOrganization(orgId, UserRole.Admin, now);
        var ownerUser = User.Create("owner@mercora.io", "Owner", "hash", now).Value;
        ownerUser.AssignToOrganization(orgId, UserRole.Owner, now);
        var memberUser = User.Create("member@mercora.io", "Member", "hash", now).Value;
        memberUser.AssignToOrganization(orgId, UserRole.Member, now);

        var adminTokenResult = await tokenHandler.ValidateTokenAsync(tokenProvider.Create(adminUser), validationParameters);
        var ownerTokenResult = await tokenHandler.ValidateTokenAsync(tokenProvider.Create(ownerUser), validationParameters);
        var memberTokenResult = await tokenHandler.ValidateTokenAsync(tokenProvider.Create(memberUser), validationParameters);

        adminTokenResult.IsValid.ShouldBeTrue();
        ownerTokenResult.IsValid.ShouldBeTrue();
        memberTokenResult.IsValid.ShouldBeTrue();

        var adminPrincipal = new ClaimsPrincipal(adminTokenResult.ClaimsIdentity);
        var ownerPrincipal = new ClaimsPrincipal(ownerTokenResult.ClaimsIdentity);
        var memberPrincipal = new ClaimsPrincipal(memberTokenResult.ClaimsIdentity);

        (await authService.AuthorizeAsync(adminPrincipal, "AdminAccess")).Succeeded.ShouldBeTrue();
        (await authService.AuthorizeAsync(ownerPrincipal, "AdminAccess")).Succeeded.ShouldBeFalse();
        (await authService.AuthorizeAsync(memberPrincipal, "AdminAccess")).Succeeded.ShouldBeFalse();

        var monitor = new StaticOptionsMonitor<AuthenticationSchemeOptions>(new AuthenticationSchemeOptions());
        var internalOpts = Options.Create(new InternalAuthOptions { ApiKey = "prod-secret-xyz" });
        var scheme = new AuthenticationScheme(InternalKeyAuthenticationDefaults.AuthenticationScheme, null, typeof(InternalKeyAuthenticationHandler));
        var okCtx = new DefaultHttpContext();
        okCtx.Request.Headers[InternalAuthOptions.HeaderName] = "prod-secret-xyz";
        var okHandler = new InternalKeyAuthenticationHandler(monitor, NullLoggerFactory.Instance, UrlEncoder.Default, internalOpts);
        await okHandler.InitializeAsync(scheme, okCtx);
        var okResult = await okHandler.AuthenticateAsync();

        okResult.Succeeded.ShouldBeTrue();
        (await authService.AuthorizeAsync(okResult.Principal!, "AdminAccess")).Succeeded.ShouldBeTrue();
    }

    [Fact]
    public void StartupConfigurationGuard_allows_dev_defaults_and_rejects_weak_prod_secrets()
    {
        var weakConfig = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Jwt:Secret"] = "mercora-super-secret-development-key-that-is-at-least-32-chars!",
                ["InternalAuth:ApiKey"] = "mercora-dev-internal-key-change-me"
            })
            .Build();

        Should.NotThrow(() => StartupConfigurationGuard.ValidateSecrets(weakConfig, isDevelopment: true));
        Should.Throw<InvalidOperationException>(() => StartupConfigurationGuard.ValidateSecrets(weakConfig, isDevelopment: false));

        var strongConfig = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Jwt:Secret"] = "9f8c2a4d6e1b3c5f7a9d0e2f4a6b8c0d1e3f5a7b9c1d3e5f7a9b0c2d4e6f8a0b",
                ["InternalAuth:ApiKey"] = "int_live_9876543210abcdef1234567890"
            })
            .Build();

        Should.NotThrow(() => StartupConfigurationGuard.ValidateSecrets(strongConfig, isDevelopment: false));
    }

    [Fact]
    public async Task Created_api_key_validates_with_ApiKeyValidator_and_health_checks_pass()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(ConnectionString)
            .Options;

        await using var db = new AppDbContext(options);
        await db.Database.MigrateAsync();

        var now = DateTimeOffset.UtcNow;
        var org = Organization.Create($"AuthOrg-{Guid.NewGuid():N}"[..24], "auth@mercora.io", 500, SubscriptionTier.Starter10K, now).Value;
        db.Organizations.Add(org);
        await db.SaveChangesAsync();

        try
        {
            var orgRepo = new OrganizationRepository(db);
            var handlers = new OrganizationHandlers(orgRepo, TimeProvider.System);
            var created = await handlers.CreateApiKeyAsync(org.Id, "Integration Key", CancellationToken.None);
            created.IsSuccess.ShouldBeTrue();

            var validator = new ApiKeyValidator(db, TimeProvider.System);
            var authResult = await validator.ValidateKeyAsync(created.Value.PlaintextKey, CancellationToken.None);
            authResult.IsSuccess.ShouldBeTrue();
            authResult.OrganizationId.ShouldBe(org.Id);

            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:Redis"] = "localhost:6379"
                })
                .Build();
            using var redis = new RedisHealthConnection(config);
            var esOptions = Options.Create(new ElasticsearchOptions { Uri = "http://localhost:9200" });
            var checker = new SystemHealthChecker(db, redis, esOptions, TimeProvider.System);
            var health = await checker.CheckReadinessAsync();
            health.IsHealthy.ShouldBeTrue();
            health.Postgres.ShouldBeTrue();
            health.Redis.ShouldBeTrue();
            health.Elasticsearch.ShouldBeTrue();
        }
        finally
        {
            var orgToRemove = await db.Organizations.FirstOrDefaultAsync(o => o.Id == org.Id);
            if (orgToRemove is not null)
            {
                db.Organizations.Remove(orgToRemove);
                await db.SaveChangesAsync();
            }
        }
    }

    private sealed class StaticOptionsMonitor<T>(T currentValue) : IOptionsMonitor<T>
    {
        public T CurrentValue => currentValue;
        public T Get(string? name) => currentValue;
        public IDisposable? OnChange(Action<T, string?> listener) => null;
    }
}
