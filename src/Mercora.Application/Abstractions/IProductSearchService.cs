namespace Mercora.Application.Abstractions;

public sealed record ProductCandidate(
    Guid CanonicalProductId,
    string MasterSku,
    string Title,
    string? Brand,
    string? Model,
    decimal MatchScore);

public sealed record ProductSearchResult(
    Guid Id,
    string MasterSku,
    string Title,
    string? Brand,
    string? Model,
    string? EanOrUpc,
    string? Mpn,
    string? CategoryPath,
    decimal? LowestPriceAed,
    decimal? HighestPriceAed,
    int StoreCount,
    string Currency = "AED",
    decimal? LowestPrice = null,
    decimal? HighestPrice = null,
    IReadOnlyList<string>? Countries = null);

public sealed record ProductSearchPagedResult(
    IReadOnlyList<ProductSearchResult> Items,
    long TotalCount,
    int Page,
    int PageSize);

public interface IProductSearchService
{
    Task<IReadOnlyList<ProductCandidate>> SearchCandidatesAsync(
        string rawTitle,
        string? rawBrand,
        string? rawAttributesJson,
        int maxCandidates = 5,
        CancellationToken cancellationToken = default);

    Task<ProductSearchPagedResult> SearchProductsAsync(
        string? query,
        string? brand,
        string? category,
        int page = 1,
        int pageSize = 20,
        string currency = "AED",
        string? country = null,
        CancellationToken cancellationToken = default);
}
