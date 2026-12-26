namespace Mercora.Infrastructure.Search;

public sealed class CanonicalProductDocument
{
    public string Id { get; set; } = string.Empty;

    public string MasterSku { get; set; } = string.Empty;

    public string Title { get; set; } = string.Empty;

    public string? Brand { get; set; }

    public string? Model { get; set; }

    public string? EanOrUpc { get; set; }

    public string? Mpn { get; set; }

    public string? CategoryPath { get; set; }

    public string NormalizedSpecsJson { get; set; } = "{}";

    public decimal? LowestPriceAed { get; set; }

    public decimal? HighestPriceAed { get; set; }

    public int StoreCount { get; set; }

    public int InStockStoreCount { get; set; }

    public List<string> Countries { get; set; } = [];

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}
