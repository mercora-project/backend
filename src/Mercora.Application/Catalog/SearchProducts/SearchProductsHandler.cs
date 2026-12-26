using Mercora.Application.Abstractions;
using Mercora.Domain.Common;

namespace Mercora.Application.Catalog.SearchProducts;

public sealed class SearchProductsHandler(IProductSearchService searchService)
{
    public async Task<Result<ProductSearchPagedResult>> HandleAsync(
        SearchProductsQuery query,
        CancellationToken cancellationToken)
    {
        var page = query.Page < 1 ? 1 : query.Page;
        var pageSize = query.PageSize is < 1 or > 100 ? 20 : query.PageSize;

        var result = await searchService.SearchProductsAsync(
            query.Query,
            query.Brand,
            query.Category,
            page,
            pageSize,
            query.Currency,
            query.Country,
            cancellationToken);

        return Result.Ok(result);
    }
}
