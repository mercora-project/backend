using Mercora.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Mercora.Infrastructure.Persistence.Seeding;

public static class StoreSeeder
{
    private static readonly DateTimeOffset SeedTimestamp = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private static readonly (Guid Id, string Name, string Domain, string CountryCode, string Currency, string CrawlerKey)[] StoreDefinitions =
    [
        (Guid.Parse("bd9ab965-f0e6-523c-8933-c0bc07eecd8d"), "Amazon", "www.amazon.ae", "AE", "AED", "amazon"),
        (Guid.Parse("bf2c2d7e-d7bb-5817-a753-635524d44e67"), "Noon", "www.noon.com", "AE", "AED", "noon"),
        (Guid.Parse("c7b9cfbc-0108-52ad-a52b-03104abf7d1f"), "Sharaf DG", "uae.sharafdg.com", "AE", "AED", "sharafdg"),
        (Guid.Parse("92162851-3353-5998-987c-a8827d5463a8"), "Jarir Bookstore", "www.jarir.com", "AE", "AED", "jarir"),
        (Guid.Parse("1845100f-1dc9-57ea-b933-120bd9d29eb0"), "Jarir Bookstore", "www.jarir.com", "SA", "SAR", "jarir"),
        (Guid.Parse("1262b78e-4060-50b0-ac53-611d57920247"), "Jarir Bookstore", "www.jarir.com", "KW", "KWD", "jarir"),
        (Guid.Parse("ab519687-288a-5679-aaa6-b0486dea36e6"), "Jarir Bookstore", "www.jarir.com", "QA", "QAR", "jarir"),
        (Guid.Parse("8ef64bdf-ddf6-5dcb-9ac0-c47064299650"), "Jarir Bookstore", "www.jarir.com", "BH", "BHD", "jarir"),
        (Guid.Parse("8f48df1d-efa8-5095-ac2e-fa0191492228"), "eXtra", "extra.com", "SA", "SAR", "extra"),
        (Guid.Parse("131253c5-63bd-561f-8e93-2a491f1e92c6"), "eXtra", "extra.com", "BH", "BHD", "extra"),
        (Guid.Parse("bef444e7-560f-599f-9856-dc8fd90fd8b9"), "eXtra", "extra.com", "OM", "OMR", "extra"),
        (Guid.Parse("fea09e8d-2209-5fc7-ae7a-20164d34b220"), "Jumbo Electronics", "jumbo.ae", "AE", "AED", "jumbo"),
        (Guid.Parse("766a7aa6-e5db-514b-a4ee-47ae655acf69"), "Carrefour", "www.carrefouruae.com", "AE", "AED", "carrefour"),
        (Guid.Parse("d64487ae-26b8-543a-9f5a-257aea267c50"), "Carrefour", "www.carrefourksa.com", "SA", "SAR", "carrefour"),
        (Guid.Parse("e8c7e13e-477b-53e3-bbc4-77e7f4e641e6"), "Carrefour", "www.carrefourqatar.com", "QA", "QAR", "carrefour"),
        (Guid.Parse("9ce7bf7a-122c-5452-b402-32e1be724a50"), "HyperMax", "www.hypermax.com.om", "OM", "OMR", "carrefour"),
        (Guid.Parse("61fe0b04-28cf-5ba1-9e38-2b4717a5c1aa"), "HyperMax", "www.hypermax.com.bh", "BH", "BHD", "carrefour"),
        (Guid.Parse("0517f6c1-ea26-54cf-8bdd-99f2701f9d32"), "HyperMax", "www.hypermax.com.kw", "KW", "KWD", "carrefour")
    ];

    public static void Seed(DbContext context)
    {
        var stores = context.Set<Store>();
        var existingIds = stores.Select(s => s.Id).ToHashSet();

        var missing = StoreDefinitions
            .Where(d => !existingIds.Contains(d.Id))
            .Select(d => Store.CreateWithId(d.Id, d.Name, d.Domain, d.CountryCode, d.Currency, d.CrawlerKey, SeedTimestamp))
            .ToList();

        if (missing.Count == 0)
        {
            return;
        }

        stores.AddRange(missing);
        context.SaveChanges();
    }

    public static async Task SeedAsync(DbContext context, CancellationToken cancellationToken = default)
    {
        var stores = context.Set<Store>();
        var existingIds = (await stores.Select(s => s.Id).ToListAsync(cancellationToken)).ToHashSet();

        var missing = StoreDefinitions
            .Where(d => !existingIds.Contains(d.Id))
            .Select(d => Store.CreateWithId(d.Id, d.Name, d.Domain, d.CountryCode, d.Currency, d.CrawlerKey, SeedTimestamp))
            .ToList();

        if (missing.Count == 0)
        {
            return;
        }

        stores.AddRange(missing);
        await context.SaveChangesAsync(cancellationToken);
    }
}
