namespace Mercora.Infrastructure.Search;

public sealed class ElasticsearchOptions
{
    public const string SectionName = "Elasticsearch";

    public string Uri { get; set; } = "http://localhost:9200";

    public string DefaultIndex { get; set; } = "canonical_products";
}
