using System.Text;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Mercora.Api.Authentication;
using Mercora.Api.Endpoints;
using Mercora.Api.Filters;
using Mercora.Api.Security;
using Mercora.Application;
using Mercora.Domain.Enums;
using Mercora.Infrastructure;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;

var builder = WebApplication.CreateBuilder(args);
StartupConfigurationGuard.ValidateSecrets(builder.Configuration, builder.Environment.IsDevelopment());

var jwtSecret = builder.Configuration["Jwt:Secret"]!;
var jwtIssuer = builder.Configuration["Jwt:Issuer"];
var jwtAudience = builder.Configuration["Jwt:Audience"];

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddProblemDetails();
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

builder.Services.AddSwaggerGen(options =>
{
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "Bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Enter your JWT token directly"
    });

    options.AddSecurityDefinition("ApiKey", new OpenApiSecurityScheme
    {
        Name = ApiKeyAuthenticationDefaults.HeaderName,
        Type = SecuritySchemeType.ApiKey,
        In = ParameterLocation.Header,
        Description = "Enter your API key in the X-Api-Key header"
    });

    options.AddSecurityDefinition("InternalKey", new OpenApiSecurityScheme
    {
        Name = InternalAuthOptions.HeaderName,
        Type = SecuritySchemeType.ApiKey,
        In = ParameterLocation.Header,
        Description = "Enter your internal admin API key in the X-Internal-Key header"
    });

    options.AddSecurityRequirement(_ => new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecuritySchemeReference("Bearer"),
            []
        },
        {
            new OpenApiSecuritySchemeReference("ApiKey"),
            []
        },
        {
            new OpenApiSecuritySchemeReference("InternalKey"),
            []
        }
    });
});

builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddScoped<QuotaDeductionFilter>();
builder.Services.Configure<InternalAuthOptions>(builder.Configuration.GetSection(InternalAuthOptions.SectionName));
builder.Services.AddScoped<InternalApiKeyFilter>();

var rateLimitOptions = builder.Configuration
    .GetSection(RateLimitingOptions.SectionName)
    .Get<RateLimitingOptions>() ?? new RateLimitingOptions();

builder.Services.Configure<RateLimitingOptions>(builder.Configuration.GetSection(RateLimitingOptions.SectionName));
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

    options.AddPolicy("auth", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = rateLimitOptions.AuthPermitLimitPerMinute < 1 ? 20 : rateLimitOptions.AuthPermitLimitPerMinute,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            }));

    options.AddPolicy("b2b-api", httpContext =>
    {
        var orgId = httpContext.User.FindFirst("organization_id")?.Value;
        var apiKey = httpContext.Request.Headers[ApiKeyAuthenticationDefaults.HeaderName].ToString();
        var partitionKey = !string.IsNullOrWhiteSpace(orgId)
            ? $"org:{orgId}"
            : (!string.IsNullOrWhiteSpace(apiKey)
                ? $"key:{apiKey}"
                : $"ip:{httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown"}");

        return RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: partitionKey,
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = rateLimitOptions.ApiPermitLimitPerMinute < 1 ? 600 : rateLimitOptions.ApiPermitLimitPerMinute,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            });
    });
});

builder.Services
    .AddAuthentication(options =>
    {
        options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
        options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
    })
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwtIssuer,
            ValidAudience = jwtAudience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSecret))
        };
    })
    .AddScheme<AuthenticationSchemeOptions, ApiKeyAuthenticationHandler>(
        ApiKeyAuthenticationDefaults.AuthenticationScheme,
        _ => { })
    .AddScheme<AuthenticationSchemeOptions, InternalKeyAuthenticationHandler>(
        InternalKeyAuthenticationDefaults.AuthenticationScheme,
        _ => { });

builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("AdminAccess", policy =>
    {
        policy.AddAuthenticationSchemes(
            JwtBearerDefaults.AuthenticationScheme,
            InternalKeyAuthenticationDefaults.AuthenticationScheme);
        policy.RequireRole(UserRole.Admin.ToString());
    });
});

var app = builder.Build();

app.UseExceptionHandler();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

app.MapHealthEndpoints();
app.MapUserEndpoints();
app.MapCreditEndpoints();
app.MapOrganizationEndpoints();
app.MapCatalogEndpoints();
app.MapAdminEndpoints();
app.MapMarketEndpoints();
app.MapAlertEndpoints();
app.MapExportEndpoints();

app.Run();
