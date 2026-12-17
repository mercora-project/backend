using Mercora.Domain.Common;
using Mercora.Domain.Enums;

namespace Mercora.Domain.Entities;

public sealed class Organization : Entity<Guid>
{
    private Organization()
    {
    }

    private Organization(
        Guid id,
        string name,
        string billingEmail,
        int creditBalance,
        SubscriptionTier tier,
        DateTimeOffset now)
    {
        Id = id;
        Name = name;
        BillingEmail = billingEmail;
        CreditBalance = creditBalance;
        Tier = tier;
        CreatedAt = now;
        UpdatedAt = now;
    }

    public string Name { get; private set; } = null!;

    public string BillingEmail { get; private set; } = null!;

    public int CreditBalance { get; private set; }

    public SubscriptionTier Tier { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static Result<Organization> Create(
        string? name,
        string? billingEmail,
        int initialCredits,
        SubscriptionTier tier,
        DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return Result.Fail<Organization>(Error.Invalid("Organization name is required."));
        }

        if (string.IsNullOrWhiteSpace(billingEmail))
        {
            return Result.Fail<Organization>(Error.Invalid("Billing email is required."));
        }

        if (initialCredits < 0)
        {
            return Result.Fail<Organization>(Error.Invalid("Initial credits cannot be negative."));
        }

        return Result.Ok(new Organization(
            Guid.NewGuid(),
            name.Trim(),
            billingEmail.Trim().ToLowerInvariant(),
            initialCredits,
            tier,
            RequireUtc(now)));
    }

    public void AddCredits(int amount, DateTimeOffset now)
    {
        if (amount <= 0)
        {
            throw new ArgumentException("Credit amount to add must be positive.", nameof(amount));
        }

        CreditBalance += amount;
        Touch(now);
    }

    public bool TryDeductCredits(int amount, DateTimeOffset now)
    {
        if (amount <= 0)
        {
            throw new ArgumentException("Credit deduction amount must be positive.", nameof(amount));
        }

        if (CreditBalance < amount)
        {
            return false;
        }

        CreditBalance -= amount;
        Touch(now);
        return true;
    }

    public void ChangeTier(SubscriptionTier tier, DateTimeOffset now)
    {
        Tier = tier;
        Touch(now);
    }

    public void UpdateBillingEmail(string billingEmail, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(billingEmail))
        {
            throw new ArgumentException("Billing email cannot be empty.", nameof(billingEmail));
        }

        BillingEmail = billingEmail.Trim().ToLowerInvariant();
        Touch(now);
    }

    private void Touch(DateTimeOffset now) => UpdatedAt = RequireUtc(now);

    private static DateTimeOffset RequireUtc(DateTimeOffset now) => now.Offset == TimeSpan.Zero
        ? now
        : throw new ArgumentException("Timestamp must be UTC.", nameof(now));
}
