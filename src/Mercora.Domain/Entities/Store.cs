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
        bool isActive,
        DateTimeOffset now)
    {
        Id = id;
        Name = name;
        Domain = domain;
        CountryCode = countryCode;
        Currency = currency;
        IsActive = isActive;
        CreatedAt = now;
        UpdatedAt = now;
    }

    public string Name { get; private set; } = null!;

    public string Domain { get; private set; } = null!;

    public string CountryCode { get; private set; } = null!;

    public string Currency { get; private set; } = null!;

    public bool IsActive { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static Result<Store> Create(
        string? name,
        string? domain,
        string? countryCode,
        string? currency,
        DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return Result.Fail<Store>(Error.Invalid("Store name is required."));
        }

        if (string.IsNullOrWhiteSpace(domain))
        {
            return Result.Fail<Store>(Error.Invalid("Store domain is required."));
        }

        var normalizedDomain = domain.Trim().ToLowerInvariant();
        var normalizedCountry = string.IsNullOrWhiteSpace(countryCode) ? "AE" : countryCode.Trim().ToUpperInvariant();
        var normalizedCurrency = string.IsNullOrWhiteSpace(currency) ? "AED" : currency.Trim().ToUpperInvariant();

        return Result.Ok(new Store(
            Guid.NewGuid(),
            name.Trim(),
            normalizedDomain,
            normalizedCountry,
            normalizedCurrency,
            isActive: true,
            RequireUtc(now)));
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
