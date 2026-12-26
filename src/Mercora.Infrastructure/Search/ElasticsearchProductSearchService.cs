using Elastic.Clients.Elasticsearch;
using Elastic.Clients.Elasticsearch.QueryDsl;
using Mercora.Application.Abstractions;
using Mercora.Domain.Common;
using Mercora.Domain.Entities;
using Mercora.Domain.Enums;
using Mercora.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Mercora.Infrastructure.Search;

public sealed class ElasticsearchProductSearchService : IProductSearchService, IProductIndexService
{
    private const string LowercaseNormalizer = "lowercase_normalizer";

    private readonly ElasticsearchClient _client;
    private readonly string _defaultIndex;
    private readonly AppDbContext _dbContext;
    private readonly ILogger<ElasticsearchProductSearchService> _logger;
    private readonly bool _isEnabled;

    public ElasticsearchProductSearchService(
        IOptions<ElasticsearchOptions> options,
        AppDbContext dbContext,
        ILogger<ElasticsearchProductSearchService> logger)
    {
        _dbContext = dbContext;
        _logger = logger;
        _defaultIndex = options.Value.DefaultIndex;

        try
        {
            var settings = new ElasticsearchClientSettings(new Uri(options.Value.Uri))
                .DefaultIndex(_defaultIndex)
                .RequestTimeout(TimeSpan.FromSeconds(3));

            _client = new ElasticsearchClient(settings);
            _isEnabled = true;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to initialize Elasticsearch client. Falling back to database search.");
            _client = new ElasticsearchClient();
            _isEnabled = false;
        }
    }

    public async Task EnsureIndexCreatedAsync(CancellationToken cancellationToken = default)
    {
        if (!_isEnabled)
        {
            return;
        }

        try
        {
            var existsResponse = await _client.Indices.ExistsAsync(_defaultIndex, cancellationToken);
            if (!existsResponse.Exists)
            {
                await _client.Indices.CreateAsync(_defaultIndex, c => c
                    .Settings(s => s
                        .Analysis(a => a
                            .Normalizers(n => n
                                .Custom(LowercaseNormalizer, cn => cn
                                    .Filter(["lowercase"])))))
                    .Mappings(m => m
                        .Properties<CanonicalProductDocument>(p => p
                            .Keyword(k => k.Id)
                            .Keyword(k => k.MasterSku)
                            .Text(t => t.Title)
                            .Keyword(k => k.Brand, kw => kw.Normalizer(LowercaseNormalizer))
                            .Keyword(k => k.Model, kw => kw.Normalizer(LowercaseNormalizer))
                            .Keyword(k => k.EanOrUpc)
                            .Keyword(k => k.Mpn, kw => kw.Normalizer(LowercaseNormalizer))
                            .Text(t => t.CategoryPath)
                            .DoubleNumber(n => n.LowestPriceAed)
                            .DoubleNumber(n => n.HighestPriceAed)
                            .IntegerNumber(n => n.StoreCount)
                            .IntegerNumber(n => n.InStockStoreCount)
                            .Keyword(k => k.Countries, kw => kw.Normalizer(LowercaseNormalizer))
                        )), cancellationToken);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not ensure Elasticsearch index '{Index}' exists.", _defaultIndex);
        }
    }

    public async Task IndexProductAsync(CanonicalProduct product, CancellationToken cancellationToken = default)
    {
        if (!_isEnabled)
        {
            return;
        }

        try
        {
            var docs = await BuildDocumentsWithAggregatesAsync([product], cancellationToken);
            var doc = docs[0];
            await _client.IndexAsync(doc, idx => idx.Index(_defaultIndex).Id(doc.Id), cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to index canonical product {Id} into Elasticsearch.", product.Id);
        }
    }

    public async Task IndexProductsAsync(IEnumerable<CanonicalProduct> products, CancellationToken cancellationToken = default)
    {
        if (!_isEnabled)
        {
            return;
        }

        try
        {
            var productList = products.ToList();
            if (productList.Count == 0)
            {
                return;
            }

            var docs = await BuildDocumentsWithAggregatesAsync(productList, cancellationToken);
            await _client.BulkAsync(b => b.Index(_defaultIndex).IndexMany(docs), cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to bulk index canonical products into Elasticsearch.");
        }
    }

    public async Task SyncProductsByIdsAsync(IReadOnlyCollection<Guid> productIds, CancellationToken cancellationToken = default)
    {
        if (!_isEnabled || productIds.Count == 0)
        {
            return;
        }

        var distinctIds = productIds.Where(id => id != Guid.Empty).Distinct().ToList();
        if (distinctIds.Count == 0)
        {
            return;
        }

        try
        {
            var products = await _dbContext.CanonicalProducts
                .AsNoTracking()
                .Where(p => distinctIds.Contains(p.Id))
                .ToListAsync(cancellationToken);

            var activeProducts = products.Where(p => p.Status == CanonicalProductStatus.Active).ToList();
            var inactiveIds = products
                .Where(p => p.Status != CanonicalProductStatus.Active)
                .Select(p => p.Id)
                .ToList();

            if (activeProducts.Count > 0)
            {
                await IndexProductsAsync(activeProducts, cancellationToken);
            }

            foreach (var inactiveId in inactiveIds)
            {
                await DeleteProductAsync(inactiveId, cancellationToken);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to sync {Count} canonical products to Elasticsearch.", distinctIds.Count);
        }
    }

    public async Task DeleteProductAsync(Guid productId, CancellationToken cancellationToken = default)
    {
        if (!_isEnabled)
        {
            return;
        }

        try
        {
            await _client.DeleteAsync(_defaultIndex, productId.ToString(), cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to delete product {Id} from Elasticsearch.", productId);
        }
    }

    public async Task<IReadOnlyList<ProductCandidate>> SearchCandidatesAsync(
        string rawTitle,
        string? rawBrand,
        string? rawAttributesJson,
        int maxCandidates = 5,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(rawTitle))
        {
            return [];
        }

        if (_isEnabled)
        {
            try
            {
                var normalizedBrand = string.IsNullOrWhiteSpace(rawBrand) ? null : rawBrand.Trim().ToLowerInvariant();
                var searchResponse = await _client.SearchAsync<CanonicalProductDocument>(s => s
                    .Indices(_defaultIndex)
                    .Size(maxCandidates)
                    .Query(q => q
                        .Bool(b =>
                        {
                            b.Should(sh => sh.MultiMatch(m => m
                                .Query(rawTitle)
                                .Fields(new[] { "title^3", "brand^2", "model^2.5", "mpn^2" })
                                .Fuzziness(new Fuzziness("AUTO"))));

                            b.MinimumShouldMatch(1);

                            if (normalizedBrand is not null)
                            {
                                b.Filter(f => f.Term(t => t.Field("brand").Value(normalizedBrand)));
                            }
                        })
                    ), cancellationToken);

                if (searchResponse.IsValidResponse && searchResponse.Hits.Count > 0)
                {
                    var maxScore = (decimal)(searchResponse.Hits.Max(h => h.Score) ?? 1.0);
                    if (maxScore <= 0m)
                    {
                        maxScore = 1.0m;
                    }

                    var results = new List<ProductCandidate>();
                    foreach (var hit in searchResponse.Hits)
                    {
                        if (hit.Source is not null && Guid.TryParse(hit.Source.Id, out var parsedId))
                        {
                            var rawScore = (decimal)(hit.Score ?? 0.0);
                            var normalizedScore = Math.Min(1.000m, Math.Round(rawScore / Math.Max(maxScore, 10.0m) * 0.95m, 3));
                            if (normalizedScore > 0.30m)
                            {
                                results.Add(new ProductCandidate(
                                    parsedId,
                                    hit.Source.MasterSku,
                                    hit.Source.Title,
                                    hit.Source.Brand,
                                    hit.Source.Model,
                                    normalizedScore));
                            }
                        }
                    }

                    if (results.Count > 0)
                    {
                        return results
                            .OrderByDescending(c => c.MatchScore)
                            .Take(maxCandidates)
                            .ToList();
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Elasticsearch candidate search failed. Using database tokenizer fallback.");
            }
        }

        return await DatabaseSearchCandidatesAsync(rawTitle, rawBrand, maxCandidates, cancellationToken);
    }

    public async Task<ProductSearchPagedResult> SearchProductsAsync(
        string? query,
        string? brand,
        string? category,
        int page = 1,
        int pageSize = 20,
        string currency = "AED",
        string? country = null,
        CancellationToken cancellationToken = default)
    {
        var targetCurrency = string.IsNullOrWhiteSpace(currency) ? "AED" : currency.Trim().ToUpperInvariant();
        var countryCodes = ParseCountryCodes(country);
        var from = (page - 1) * pageSize;

        if (_isEnabled)
        {
            try
            {
                var normalizedBrand = string.IsNullOrWhiteSpace(brand) ? null : brand.Trim().ToLowerInvariant();
                var searchResponse = await _client.SearchAsync<CanonicalProductDocument>(s => s
                    .Indices(_defaultIndex)
                    .From(from)
                    .Size(pageSize)
                    .Query(q => q.Bool(b =>
                    {
                        if (!string.IsNullOrWhiteSpace(query))
                        {
                            b.Must(m => m.MultiMatch(mm => mm
                                .Query(query)
                                .Fields(new[] { "title^3", "brand^2", "model^2", "mpn^2", "categoryPath" })
                                .Fuzziness(new Fuzziness("AUTO"))));
                        }

                        if (normalizedBrand is not null)
                        {
                            b.Filter(f => f.Term(t => t.Field("brand").Value(normalizedBrand)));
                        }

                        if (!string.IsNullOrWhiteSpace(category))
                        {
                            b.Filter(f => f.Match(m => m.Field("categoryPath").Query(category.Trim())));
                        }

                        if (countryCodes.Count > 0)
                        {
                            var loweredCountries = countryCodes.Select(c => FieldValue.String(c.ToLowerInvariant())).ToArray();
                            b.Filter(f => f.Terms(t => t.Field("countries").Terms(new TermsQueryField(loweredCountries))));
                        }
                    })), cancellationToken);

                if (searchResponse.IsValidResponse)
                {
                    var hits = searchResponse.Hits
                        .Where(h => h.Source is not null && Guid.TryParse(h.Source.Id, out _))
                        .ToList();

                    Dictionary<Guid, CountryAggregate>? scopedAggregates = null;
                    if (countryCodes.Count > 0 && hits.Count > 0)
                    {
                        var pageIds = hits.Select(h => Guid.Parse(h.Source!.Id)).ToList();
                        scopedAggregates = await LoadCountryScopedAggregatesAsync(pageIds, countryCodes, cancellationToken);
                    }

                    var items = hits
                        .Select(h =>
                        {
                            var src = h.Source!;
                            var id = Guid.Parse(src.Id);
                            decimal? lowest = src.LowestPriceAed;
                            decimal? highest = src.HighestPriceAed;
                            var storeCount = src.StoreCount;
                            IReadOnlyList<string> countries = src.Countries;

                            if (scopedAggregates is not null && scopedAggregates.TryGetValue(id, out var agg))
                            {
                                lowest = agg.LowestPriceAed;
                                highest = agg.HighestPriceAed;
                                storeCount = agg.StoreCount;
                                countries = agg.Countries;
                            }

                            var lowestConverted = lowest.HasValue ? ExchangeRateHelper.Convert(lowest.Value, "AED", targetCurrency) : (decimal?)null;
                            var highestConverted = highest.HasValue ? ExchangeRateHelper.Convert(highest.Value, "AED", targetCurrency) : (decimal?)null;

                            return new ProductSearchResult(
                                id,
                                src.MasterSku,
                                src.Title,
                                src.Brand,
                                src.Model,
                                src.EanOrUpc,
                                src.Mpn,
                                src.CategoryPath,
                                lowest,
                                highest,
                                storeCount,
                                targetCurrency,
                                lowestConverted,
                                highestConverted,
                                countries);
                        })
                        .ToList();

                    return new ProductSearchPagedResult(items, searchResponse.Total, page, pageSize);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Elasticsearch search query failed. Using database fallback.");
            }
        }

        return await DatabaseSearchProductsAsync(query, brand, category, page, pageSize, targetCurrency, countryCodes, cancellationToken);
    }

    private async Task<IReadOnlyList<ProductCandidate>> DatabaseSearchCandidatesAsync(
        string rawTitle,
        string? rawBrand,
        int maxCandidates,
        CancellationToken cancellationToken)
    {
        var tokens = Tokenize(rawTitle);
        if (tokens.Count == 0)
        {
            return [];
        }

        var normalizedBrand = rawBrand?.Trim().ToLowerInvariant();
        var q = _dbContext.CanonicalProducts
            .AsNoTracking()
            .Where(p => p.Status == CanonicalProductStatus.Active);

        if (!string.IsNullOrWhiteSpace(normalizedBrand))
        {
            q = q.Where(p => p.Brand != null && p.Brand.ToLower() == normalizedBrand);
        }

        var products = await q
            .OrderByDescending(p => p.UpdatedAt)
            .Take(100)
            .ToListAsync(cancellationToken);

        var scored = new List<ProductCandidate>();

        foreach (var p in products)
        {
            var targetTokens = Tokenize(p.Title);
            var score = CalculateSimilarity(tokens, targetTokens);

            if (score > 0.30m)
            {
                scored.Add(new ProductCandidate(p.Id, p.MasterSku, p.Title, p.Brand, p.Model, score));
            }
        }

        return scored
            .OrderByDescending(c => c.MatchScore)
            .Take(maxCandidates)
            .ToList();
    }

    private async Task<ProductSearchPagedResult> DatabaseSearchProductsAsync(
        string? query,
        string? brand,
        string? category,
        int page,
        int pageSize,
        string currency,
        IReadOnlyList<string> countryCodes,
        CancellationToken cancellationToken)
    {
        var dbQuery = _dbContext.CanonicalProducts
            .AsNoTracking()
            .Where(p => p.Status == CanonicalProductStatus.Active);

        if (!string.IsNullOrWhiteSpace(brand))
        {
            var bLower = brand.Trim().ToLower();
            dbQuery = dbQuery.Where(p => p.Brand != null && p.Brand.ToLower() == bLower);
        }

        if (!string.IsNullOrWhiteSpace(category))
        {
            var cLower = category.Trim().ToLower();
            dbQuery = dbQuery.Where(p => p.CategoryPath != null && p.CategoryPath.ToLower().Contains(cLower));
        }

        if (!string.IsNullOrWhiteSpace(query))
        {
            var qLower = query.Trim().ToLower();
            dbQuery = dbQuery.Where(p =>
                p.Title.ToLower().Contains(qLower) ||
                (p.Brand != null && p.Brand.ToLower().Contains(qLower)) ||
                (p.Model != null && p.Model.ToLower().Contains(qLower)) ||
                (p.Mpn != null && p.Mpn.ToLower().Contains(qLower)));
        }

        if (countryCodes.Count > 0)
        {
            var matchingStoreIds = await _dbContext.Stores
                .AsNoTracking()
                .Where(s => countryCodes.Contains(s.CountryCode))
                .Select(s => s.Id)
                .ToListAsync(cancellationToken);

            var productIdsInCountries = _dbContext.StoreListings
                .AsNoTracking()
                .Where(l => l.CanonicalProductId.HasValue && matchingStoreIds.Contains(l.StoreId))
                .Select(l => l.CanonicalProductId!.Value);

            dbQuery = dbQuery.Where(p => productIdsInCountries.Contains(p.Id));
        }

        var total = await dbQuery.LongCountAsync(cancellationToken);
        var list = await dbQuery
            .OrderByDescending(p => p.UpdatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        var productIds = list.Select(p => p.Id).ToList();
        var aggregates = await LoadCountryScopedAggregatesAsync(productIds, countryCodes, cancellationToken);

        var items = list.Select(p =>
        {
            aggregates.TryGetValue(p.Id, out var agg);
            var lowest = agg?.LowestPriceAed;
            var highest = agg?.HighestPriceAed;
            var storeCount = agg?.StoreCount ?? 0;
            IReadOnlyList<string> countries = agg?.Countries ?? [];
            var lowestConverted = lowest.HasValue ? ExchangeRateHelper.Convert(lowest.Value, "AED", currency) : (decimal?)null;
            var highestConverted = highest.HasValue ? ExchangeRateHelper.Convert(highest.Value, "AED", currency) : (decimal?)null;

            return new ProductSearchResult(
                p.Id,
                p.MasterSku,
                p.Title,
                p.Brand,
                p.Model,
                p.EanOrUpc,
                p.Mpn,
                p.CategoryPath,
                lowest,
                highest,
                storeCount,
                currency,
                lowestConverted,
                highestConverted,
                countries);
        }).ToList();

        return new ProductSearchPagedResult(items, total, page, pageSize);
    }

    private async Task<List<CanonicalProductDocument>> BuildDocumentsWithAggregatesAsync(
        IReadOnlyList<CanonicalProduct> products,
        CancellationToken cancellationToken)
    {
        var productIds = products.Select(p => p.Id).ToList();
        var aggregates = await LoadCountryScopedAggregatesAsync(productIds, [], cancellationToken);

        return products.Select(p =>
        {
            aggregates.TryGetValue(p.Id, out var agg);
            return new CanonicalProductDocument
            {
                Id = p.Id.ToString(),
                MasterSku = p.MasterSku,
                Title = p.Title,
                Brand = p.Brand,
                Model = p.Model,
                EanOrUpc = p.EanOrUpc,
                Mpn = p.Mpn,
                CategoryPath = p.CategoryPath,
                NormalizedSpecsJson = p.NormalizedSpecsJson,
                LowestPriceAed = agg?.LowestPriceAed,
                HighestPriceAed = agg?.HighestPriceAed,
                StoreCount = agg?.StoreCount ?? 0,
                InStockStoreCount = agg?.InStockStoreCount ?? 0,
                Countries = agg?.Countries.ToList() ?? [],
                CreatedAt = p.CreatedAt,
                UpdatedAt = p.UpdatedAt
            };
        }).ToList();
    }

    private async Task<Dictionary<Guid, CountryAggregate>> LoadCountryScopedAggregatesAsync(
        IReadOnlyCollection<Guid> productIds,
        IReadOnlyList<string> countryCodes,
        CancellationToken cancellationToken)
    {
        if (productIds.Count == 0)
        {
            return [];
        }

        var stores = await _dbContext.Stores
            .AsNoTracking()
            .ToDictionaryAsync(s => s.Id, s => s.CountryCode.ToUpperInvariant(), cancellationToken);

        var countryFilter = countryCodes.Count > 0 ? countryCodes.ToHashSet(StringComparer.OrdinalIgnoreCase) : null;

        var listings = await _dbContext.StoreListings
            .AsNoTracking()
            .Where(l => l.CanonicalProductId.HasValue && productIds.Contains(l.CanonicalProductId.Value))
            .ToListAsync(cancellationToken);

        var result = new Dictionary<Guid, CountryAggregate>();

        foreach (var group in listings.GroupBy(l => l.CanonicalProductId!.Value))
        {
            var filtered = group
                .Select(l =>
                {
                    stores.TryGetValue(l.StoreId, out var cc);
                    return (Listing: l, CountryCode: cc);
                })
                .Where(x => countryFilter is null || (x.CountryCode is not null && countryFilter.Contains(x.CountryCode)))
                .ToList();

            var inStockPrices = filtered
                .Where(x => x.Listing.InStock && x.Listing.CurrentPriceAed.HasValue)
                .Select(x => x.Listing.CurrentPriceAed!.Value)
                .ToList();

            var lowest = inStockPrices.Count > 0 ? inStockPrices.Min() : (decimal?)null;
            var highest = inStockPrices.Count > 0 ? inStockPrices.Max() : (decimal?)null;
            var storeCount = filtered.Select(x => x.Listing.StoreId).Distinct().Count();
            var inStockStoreCount = filtered.Where(x => x.Listing.InStock).Select(x => x.Listing.StoreId).Distinct().Count();
            var countries = filtered
                .Where(x => !string.IsNullOrWhiteSpace(x.CountryCode))
                .Select(x => x.CountryCode!)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(c => c, StringComparer.OrdinalIgnoreCase)
                .ToList();

            result[group.Key] = new CountryAggregate(lowest, highest, storeCount, inStockStoreCount, countries);
        }

        return result;
    }

    public static IReadOnlyList<string> ParseCountryCodes(string? country)
    {
        if (string.IsNullOrWhiteSpace(country))
        {
            return [];
        }

        return country
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(c => c.ToUpperInvariant())
            .Where(c => c.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(c => c, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static HashSet<string> Tokenize(string text)
    {
        var clean = new string(text.Select(c => char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : ' ').ToArray());
        return clean.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(t => t.Length > 1)
            .ToHashSet();
    }

    private static decimal CalculateSimilarity(HashSet<string> source, HashSet<string> target)
    {
        if (source.Count == 0 || target.Count == 0)
        {
            return 0m;
        }

        var intersection = source.Intersect(target).Count();
        var total = Math.Max(source.Count, target.Count);

        return Math.Round((decimal)intersection / total, 3);
    }

    private sealed record CountryAggregate(
        decimal? LowestPriceAed,
        decimal? HighestPriceAed,
        int StoreCount,
        int InStockStoreCount,
        IReadOnlyList<string> Countries);
}
