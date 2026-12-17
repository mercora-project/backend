namespace Mercora.Application.Billing;

public static class BillingPlans
{
    public static readonly CreditPackage Starter10K = new(
        Id: "starter_10k",
        Name: "Starter 10K Pack",
        Credits: 10_000,
        PriceAed: 0.00m,
        OriginalPriceAed: 220.00m,
        Description: "10,000 product intelligence requests (Free promotional rate).",
        IsFreePromo: true);

    public static readonly CreditPackage Pro100K = new(
        Id: "pro_100k",
        Name: "Pro 100K Pack",
        Credits: 100_000,
        PriceAed: 0.00m,
        OriginalPriceAed: 1100.00m,
        Description: "100,000 product intelligence requests (Free promotional rate).",
        IsFreePromo: true);

    public static readonly CreditPackage Enterprise1M = new(
        Id: "enterprise_1m",
        Name: "Enterprise 1M Pack",
        Credits: 1_000_000,
        PriceAed: 0.00m,
        OriginalPriceAed: 7350.00m,
        Description: "1,000,000 product intelligence requests (Free promotional rate).",
        IsFreePromo: true);

    public static IReadOnlyList<CreditPackage> All { get; } =
    [
        Starter10K,
        Pro100K,
        Enterprise1M
    ];

    public static CreditPackage? FindById(string packageId)
    {
        if (string.IsNullOrWhiteSpace(packageId))
        {
            return null;
        }

        var normalized = packageId.Trim().ToLowerInvariant();
        return All.FirstOrDefault(p => p.Id == normalized);
    }
}
