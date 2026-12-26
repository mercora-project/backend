using Mercora.Application.Abstractions;

namespace Mercora.Integration.Tests.Fakes;

public sealed class FakeProductSearchService : IProductSearchService
{
    public List<ProductCandidate> CandidatesToReturn { get; set; } = [];
    public List<ProductSearchResult> SearchResultsToReturn { get; set; } = [];

    public Task<IReadOnlyList<ProductCandidate>> SearchCandidatesAsync(
        string rawTitle,
        string? rawBrand,
        string? rawAttributesJson,
        int maxCandidates = 5,
        CancellationToken cancellationToken = default)
    {
        IReadOnlyList<ProductCandidate> result = CandidatesToReturn.Take(maxCandidates).ToList();
        return Task.FromResult(result);
    }

    public Task<ProductSearchPagedResult> SearchProductsAsync(
        string? query,
        string? brand,
        string? category,
        int page = 1,
        int pageSize = 20,
        string currency = "AED",
        string? country = null,
        CancellationToken cancellationToken = default)
    {
        var items = SearchResultsToReturn
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToList();

        return Task.FromResult(new ProductSearchPagedResult(items, SearchResultsToReturn.Count, page, pageSize));
    }
}
