using Mercora.Domain.Common;

namespace Mercora.Domain.Entities;

public sealed class Store : Entity<Guid>
{
    private Store()
    {
    }

    private Store(
        Guid id,
        string name,
        string domain,
        string countryCode,
        string currency,
        string crawlerKey,
        int discoveryIntervalHours,
        int refreshIntervalMinutes,
        bool isActive,
        DateTimeOffset now)
    {
        Id = id;
        Name = name;
        Domain = domain;
        CountryCode = countryCode;
        Currency = currency;
        CrawlerKey = crawlerKey;
        DiscoveryIntervalHours = discoveryIntervalHours;
        RefreshIntervalMinutes = refreshIntervalMinutes;
        IsActive = isActive;
        CreatedAt = now;
        UpdatedAt = now;
    }

    public string Name { get; private set; } = null!;

    public string Domain { get; private set; } = null!;

    public string CountryCode { get; private set; } = null!;

    public string Currency { get; private set; } = null!;

    public string CrawlerKey { get; private set; } = null!;

    public int DiscoveryIntervalHours { get; private set; } = 168;

    public int RefreshIntervalMinutes { get; private set; } = 30;

    public DateTimeOffset? LastDiscoveryTriggeredAt { get; private set; }

    public DateTimeOffset? LastRefreshDispatchedAt { get; private set; }

    public bool IsActive { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static Result<Store> Create(
        string? name,
        string? domain,
        string? countryCode,
        string? currency,
        DateTimeOffset now,
        string? crawlerKey = null,
        int discoveryIntervalHours = 168,
        int refreshIntervalMinutes = 30)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return Result.Fail<Store>(Error.Invalid("Store name is required."));
        }

        if (string.IsNullOrWhiteSpace(domain))
        {
            return Result.Fail<Store>(Error.Invalid("Store domain is required."));
        }

        if (discoveryIntervalHours < 1)
        {
            return Result.Fail<Store>(Error.Invalid("Discovery interval must be at least 1 hour."));
        }

        if (refreshIntervalMinutes is < 5 or > 180)
        {
            return Result.Fail<Store>(Error.Invalid("Refresh interval must be between 5 and 180 minutes."));
        }

        var trimmedName = name.Trim();
        var normalizedDomain = domain.Trim().ToLowerInvariant();
        var normalizedCountry = string.IsNullOrWhiteSpace(countryCode) ? "AE" : countryCode.Trim().ToUpperInvariant();
        var normalizedCurrency = string.IsNullOrWhiteSpace(currency) ? "AED" : currency.Trim().ToUpperInvariant();
        var normalizedCrawlerKey = string.IsNullOrWhiteSpace(crawlerKey)
            ? trimmedName.ToLowerInvariant()
            : crawlerKey.Trim().ToLowerInvariant();

        return Result.Ok(new Store(
            Guid.NewGuid(),
            trimmedName,
            normalizedDomain,
            normalizedCountry,
            normalizedCurrency,
            normalizedCrawlerKey,
            discoveryIntervalHours,
            refreshIntervalMinutes,
            isActive: true,
            RequireUtc(now)));
    }

    public static Store CreateWithId(
        Guid id,
        string name,
        string domain,
        string countryCode,
        string currency,
        string crawlerKey,
        DateTimeOffset now,
        int discoveryIntervalHours = 168,
        int refreshIntervalMinutes = 30)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Store ID cannot be empty.", nameof(id));
        }

        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("Store name is required.", nameof(name));
        }

        if (string.IsNullOrWhiteSpace(domain))
        {
            throw new ArgumentException("Store domain is required.", nameof(domain));
        }

        if (string.IsNullOrWhiteSpace(crawlerKey))
        {
            throw new ArgumentException("Crawler key is required.", nameof(crawlerKey));
        }

        if (discoveryIntervalHours < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(discoveryIntervalHours), "Discovery interval must be at least 1 hour.");
        }

        if (refreshIntervalMinutes is < 5 or > 180)
        {
            throw new ArgumentOutOfRangeException(nameof(refreshIntervalMinutes), "Refresh interval must be between 5 and 180 minutes.");
        }

        return new Store(
            id,
            name.Trim(),
            domain.Trim().ToLowerInvariant(),
            countryCode.Trim().ToUpperInvariant(),
            currency.Trim().ToUpperInvariant(),
            crawlerKey.Trim().ToLowerInvariant(),
            discoveryIntervalHours,
            refreshIntervalMinutes,
            isActive: true,
            RequireUtc(now));
    }

    public Result UpdateSchedule(int discoveryIntervalHours, int refreshIntervalMinutes, DateTimeOffset now)
    {
        if (discoveryIntervalHours < 1)
        {
            return Result.Fail(Error.Invalid("Discovery interval must be at least 1 hour."));
        }

        if (refreshIntervalMinutes is < 5 or > 180)
        {
            return Result.Fail(Error.Invalid("Refresh interval must be between 5 and 180 minutes."));
        }

        DiscoveryIntervalHours = discoveryIntervalHours;
        RefreshIntervalMinutes = refreshIntervalMinutes;
        Touch(now);

        return Result.Ok();
    }

    public void MarkDiscoveryTriggered(DateTimeOffset now)
    {
        var utc = RequireUtc(now);
        LastDiscoveryTriggeredAt = utc;
        UpdatedAt = utc;
    }

    public void MarkRefreshDispatched(DateTimeOffset now)
    {
        var utc = RequireUtc(now);
        LastRefreshDispatchedAt = utc;
        UpdatedAt = utc;
    }

    public void Deactivate(DateTimeOffset now)
    {
        IsActive = false;
        Touch(now);
    }

    public void Activate(DateTimeOffset now)
    {
        IsActive = true;
        Touch(now);
    }

    public void UpdateDetails(string name, string domain, DateTimeOffset now)
    {
        if (!string.IsNullOrWhiteSpace(name))
        {
            Name = name.Trim();
        }

        if (!string.IsNullOrWhiteSpace(domain))
        {
            Domain = domain.Trim().ToLowerInvariant();
        }

        Touch(now);
    }

    private void Touch(DateTimeOffset now) => UpdatedAt = RequireUtc(now);

    private static DateTimeOffset RequireUtc(DateTimeOffset now) => now.Offset == TimeSpan.Zero
        ? now
        : throw new ArgumentException("Timestamp must be UTC.", nameof(now));
}
