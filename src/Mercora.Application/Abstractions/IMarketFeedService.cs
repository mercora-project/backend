using Mercora.Application.Market;

namespace Mercora.Application.Abstractions;

public interface IMarketFeedService
{
    Task<PagedResult<MarketChangeEventDto>> GetMarketChangesAsync(
        MarketChangesQuery query,
        CancellationToken cancellationToken = default);

    Task<PagedResult<PriceDisparityItemDto>> GetPriceDisparityAsync(
        PriceDisparityQuery query,
        CancellationToken cancellationToken = default);

    Task<PagedResult<BuyBoxLossItemDto>> GetBuyBoxLossesAsync(
        BuyBoxLossesQuery query,
        CancellationToken cancellationToken = default);
}
