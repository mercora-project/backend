using Elastic.Clients.Elasticsearch;
using Elastic.Clients.Elasticsearch.QueryDsl;
using Mercora.Application.Abstractions;
using Mercora.Domain.Entities;
using Mercora.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Mercora.Infrastructure.Search;

public sealed class ElasticsearchProductSearchService : IProductSearchService, IProductIndexService
{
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
                    .Mappings(m => m
                        .Properties<CanonicalProductDocument>(p => p
                            .Keyword(k => k.Id)
                            .Keyword(k => k.MasterSku)
                            .Text(t => t.Title)
                            .Keyword(k => k.Brand)
                            .Keyword(k => k.Model)
                            .Keyword(k => k.EanOrUpc)
                            .Keyword(k => k.Mpn)
                            .Text(t => t.CategoryPath)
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
            var doc = MapToDocument(product);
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
            var docs = products.Select(MapToDocument).ToList();
            if (docs.Count == 0)
            {
                return;
            }

            await _client.BulkAsync(b => b.Index(_defaultIndex).IndexMany(docs), cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to bulk index canonical products into Elasticsearch.");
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

                            if (!string.IsNullOrWhiteSpace(rawBrand))
                            {
                                b.Filter(f => f.Term(t => t.Field("brand").Value(rawBrand.Trim())));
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
        CancellationToken cancellationToken = default)
    {
        var targetCurrency = string.IsNullOrWhiteSpace(currency) ? "AED" : currency.Trim().ToUpperInvariant();
        var from = (page - 1) * pageSize;

        if (_isEnabled)
        {
            try
            {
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

                        if (!string.IsNullOrWhiteSpace(brand))
                        {
                            b.Filter(f => f.Term(t => t.Field("brand").Value(brand.Trim())));
                        }

                        if (!string.IsNullOrWhiteSpace(category))
                        {
                            b.Filter(f => f.Match(m => m.Field("categoryPath").Query(category.Trim())));
                        }
                    })), cancellationToken);

                if (searchResponse.IsValidResponse)
                {
                    var items = searchResponse.Hits
                        .Where(h => h.Source is not null && Guid.TryParse(h.Source.Id, out _))
                        .Select(h =>
                        {
                            var lowest = h.Source!.LowestPriceAed;
                            var highest = h.Source.HighestPriceAed;
                            var lowestConverted = lowest.HasValue ? Mercora.Domain.Common.ExchangeRateHelper.Convert(lowest.Value, "AED", targetCurrency) : (decimal?)null;
                            var highestConverted = highest.HasValue ? Mercora.Domain.Common.ExchangeRateHelper.Convert(highest.Value, "AED", targetCurrency) : (decimal?)null;

                            return new ProductSearchResult(
                                Guid.Parse(h.Source.Id),
                                h.Source.MasterSku,
                                h.Source.Title,
                                h.Source.Brand,
                                h.Source.Model,
                                h.Source.EanOrUpc,
                                h.Source.Mpn,
                                h.Source.CategoryPath,
                                lowest,
                                highest,
                                h.Source.StoreCount,
                                targetCurrency,
                                lowestConverted,
                                highestConverted);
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

        return await DatabaseSearchProductsAsync(query, brand, category, page, pageSize, targetCurrency, cancellationToken);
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
        var q = _dbContext.CanonicalProducts.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(normalizedBrand))
        {
            q = q.Where(p => p.Brand.ToLower() == normalizedBrand);
        }

        var products = await q.Take(100).ToListAsync(cancellationToken);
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
        CancellationToken cancellationToken)
    {
        var dbQuery = _dbContext.CanonicalProducts.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(brand))
        {
            var bLower = brand.Trim().ToLower();
            dbQuery = dbQuery.Where(p => p.Brand.ToLower() == bLower);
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
                p.Brand.ToLower().Contains(qLower) ||
                (p.Model != null && p.Model.ToLower().Contains(qLower)) ||
                (p.Mpn != null && p.Mpn.ToLower().Contains(qLower)));
        }

        var total = await dbQuery.LongCountAsync(cancellationToken);
        var list = await dbQuery
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        var productIds = list.Select(p => p.Id).ToList();
        var listings = await _dbContext.StoreListings
            .AsNoTracking()
            .Where(l => l.CanonicalProductId.HasValue && productIds.Contains(l.CanonicalProductId.Value))
            .ToListAsync(cancellationToken);

        var items = list.Select(p =>
        {
            var matchingListings = listings.Where(l => l.CanonicalProductId == p.Id).ToList();
            var inStockPrices = matchingListings
                .Where(l => l.InStock && l.CurrentPriceAed.HasValue)
                .Select(l => l.CurrentPriceAed!.Value)
                .ToList();

            var lowest = inStockPrices.Count > 0 ? inStockPrices.Min() : (decimal?)null;
            var highest = inStockPrices.Count > 0 ? inStockPrices.Max() : (decimal?)null;
            var lowestConverted = lowest.HasValue ? Mercora.Domain.Common.ExchangeRateHelper.Convert(lowest.Value, "AED", currency) : (decimal?)null;
            var highestConverted = highest.HasValue ? Mercora.Domain.Common.ExchangeRateHelper.Convert(highest.Value, "AED", currency) : (decimal?)null;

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
                matchingListings.Count,
                currency,
                lowestConverted,
                highestConverted);
        }).ToList();

        return new ProductSearchPagedResult(items, total, page, pageSize);
    }

    private static CanonicalProductDocument MapToDocument(CanonicalProduct product) => new()
    {
        Id = product.Id.ToString(),
        MasterSku = product.MasterSku,
        Title = product.Title,
        Brand = product.Brand,
        Model = product.Model,
        EanOrUpc = product.EanOrUpc,
        Mpn = product.Mpn,
        CategoryPath = product.CategoryPath,
        NormalizedSpecsJson = product.NormalizedSpecsJson,
        CreatedAt = product.CreatedAt,
        UpdatedAt = product.UpdatedAt
    };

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
}
