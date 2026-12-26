using Mercora.Application.Abstractions;
using Mercora.Infrastructure.Billing;
using Mercora.Infrastructure.Email;
using Mercora.Infrastructure.Persistence;
using Mercora.Infrastructure.Persistence.Repositories;
using Mercora.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Mercora.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
        => services
            .AddTime()
            .AddSecurity(configuration)
            .AddEmail(configuration)
            .AddPersistence(configuration);

    private static IServiceCollection AddTime(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);

        return services;
    }

    private static IServiceCollection AddSecurity(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.Configure<JwtOptions>(configuration.GetSection(JwtOptions.SectionName));
        services.AddSingleton<ITokenProvider, JwtTokenProvider>();
        services.AddSingleton<IPasswordHasher, Pbkdf2PasswordHasher>();
        services.AddScoped<IApiKeyValidator, ApiKeyValidator>();

        return services;
    }

    private static IServiceCollection AddEmail(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.Configure<SmtpOptions>(configuration.GetSection(SmtpOptions.SectionName));
        services.AddSingleton<IEmailService, SmtpEmailService>();

        return services;
    }

    private static IServiceCollection AddPersistence(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Postgres")
            ?? throw new InvalidOperationException(
                "Connection string 'Postgres' is not configured.");

        services.AddDbContext<AppDbContext>(options =>
            options
                .UseNpgsql(connectionString)
                .UseSeeding((context, _) => Persistence.Seeding.StoreSeeder.Seed(context))
                .UseAsyncSeeding((context, _, cancellationToken) => Persistence.Seeding.StoreSeeder.SeedAsync(context, cancellationToken)));
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IOrganizationRepository, OrganizationRepository>();
        services.AddScoped<IPasswordResetTokenRepository, PasswordResetTokenRepository>();
        services.AddSingleton<Health.RedisHealthConnection>();
        services.AddScoped<ISystemHealthChecker, Health.SystemHealthChecker>();
        services.AddScoped<IStoreListingRepository, StoreListingRepository>();
        services.AddScoped<IStoreRepository, StoreRepository>();
        services.AddScoped<ICanonicalProductRepository, CanonicalProductRepository>();
        services.AddScoped<ICanonicalProductMergeService, Persistence.Services.CanonicalProductMergeService>();
        services.AddScoped<IQuotaService, QuotaService>();
        services.Configure<Search.ElasticsearchOptions>(configuration.GetSection(Search.ElasticsearchOptions.SectionName));
        services.AddScoped<Search.ElasticsearchProductSearchService>();
        services.AddScoped<IProductSearchService>(sp => sp.GetRequiredService<Search.ElasticsearchProductSearchService>());
        services.AddScoped<IProductIndexService>(sp => sp.GetRequiredService<Search.ElasticsearchProductSearchService>());
        services.AddHostedService<Search.SearchIndexInitializerHostedService>();

        services.AddScoped<IBulkListingIngestionService, Ingestion.PostgresBulkListingIngestionService>();
        services.AddSingleton<IListingIngestionQueue, Ingestion.RedisListingIngestionQueue>();
        services.Configure<Application.Crawling.CrawlerSchedulerOptions>(configuration.GetSection(Application.Crawling.CrawlerSchedulerOptions.SectionName));
        services.AddSingleton<ICrawlerDispatchQueue, Crawling.RedisCrawlerDispatchQueue>();
        services.AddScoped<IMarketFeedService, Market.PostgresMarketFeedService>();
        services.AddScoped<IDataExportService, Exports.PostgresDataExportService>();
        services.AddScoped<IAlertRepository, Alerts.AlertRepository>();
        services.Configure<Alerts.WebhookOptions>(configuration.GetSection(Alerts.WebhookOptions.SectionName));
        services.AddSingleton<IWebhookSender, Alerts.HttpWebhookSender>();

        services.AddSingleton<ICacheService, Caching.MemoryCacheService>();

        return services;
    }
}
