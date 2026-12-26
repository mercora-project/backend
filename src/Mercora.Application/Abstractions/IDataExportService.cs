using Mercora.Application.Exports;

namespace Mercora.Application.Abstractions;

public interface IDataExportService
{
    Task WriteCatalogExportAsync(
        CatalogExportQuery query,
        Stream outputStream,
        CancellationToken cancellationToken = default);

    Task WriteMarketChangesExportAsync(
        MarketChangesExportQuery query,
        Stream outputStream,
        CancellationToken cancellationToken = default);
}
