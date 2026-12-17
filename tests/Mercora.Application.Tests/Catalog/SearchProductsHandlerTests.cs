using Mercora.Application.Abstractions;
using Mercora.Application.Catalog.SearchProducts;
using Mercora.Application.Tests.Fakes;
using Shouldly;

namespace Mercora.Application.Tests.Catalog;

public class SearchProductsHandlerTests
{
    [Fact]
    public async Task Search_returns_paged_results_from_service()
    {
        var searchService = new FakeProductSearchService();
        var id1 = Guid.NewGuid();
        var id2 = Guid.NewGuid();

        searchService.SearchResultsToReturn.Add(new ProductSearchResult(
            id1, "MERC-APL-1", "Apple iPhone 16", "Apple", "16", "0123456789", null, "Phones", 3999m, 4299m, 3));
        searchService.SearchResultsToReturn.Add(new ProductSearchResult(
            id2, "MERC-APL-2", "Apple iPhone 16 Pro", "Apple", "16 Pro", "0123456788", null, "Phones", 4699m, 4999m, 2));

        var handler = new SearchProductsHandler(searchService);
        var query = new SearchProductsQuery("iphone", "Apple", "Phones", 1, 10);

        var result = await handler.HandleAsync(query, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        result.Value.TotalCount.ShouldBe(2);
        result.Value.Items.Count.ShouldBe(2);
        result.Value.Page.ShouldBe(1);
        result.Value.PageSize.ShouldBe(10);
        result.Value.Items[0].Id.ShouldBe(id1);
        result.Value.Items[0].Brand.ShouldBe("Apple");
    }

    [Fact]
    public async Task Search_sanitizes_page_and_pageSize()
    {
        var searchService = new FakeProductSearchService();
        var handler = new SearchProductsHandler(searchService);

        var query = new SearchProductsQuery("test", null, null, -5, 500);
        var result = await handler.HandleAsync(query, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Page.ShouldBe(1);
        result.Value.PageSize.ShouldBe(20);
    }
}
