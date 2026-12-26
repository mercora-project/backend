namespace Mercora.Domain.Common;

public static class ExchangeRateHelper
{
    private static readonly Dictionary<string, decimal> DefaultPegRates = new(StringComparer.OrdinalIgnoreCase)
    {
        ["USD"] = 1.000000m,
        ["AED"] = 3.672500m,
        ["SAR"] = 3.750000m,
        ["QAR"] = 3.640000m,
        ["KWD"] = 0.307000m,
        ["BHD"] = 0.376000m,
        ["OMR"] = 0.384500m,
        ["EGP"] = 48.500000m
    };

    public static int GetDecimalPlaces(string currency)
    {
        var norm = string.IsNullOrWhiteSpace(currency) ? "AED" : currency.Trim().ToUpperInvariant();
        return norm is "KWD" or "BHD" or "OMR" ? 3 : 2;
    }

    public static decimal GetDefaultFxRate(string currency)
    {
        var norm = string.IsNullOrWhiteSpace(currency) ? "AED" : currency.Trim().ToUpperInvariant();
        return DefaultPegRates.TryGetValue(norm, out var rate) ? rate : 1.000000m;
    }

    public static decimal ConvertToUsd(decimal amount, string currency, decimal? customFxRate = null)
    {
        var rate = customFxRate.HasValue && customFxRate.Value > 0
            ? customFxRate.Value
            : GetDefaultFxRate(currency);

        return rate > 0 ? Math.Round(amount / rate, 2) : amount;
    }

    public static decimal ConvertFromUsd(decimal amountUsd, string targetCurrency, decimal? customFxRate = null)
    {
        var rate = customFxRate.HasValue && customFxRate.Value > 0
            ? customFxRate.Value
            : GetDefaultFxRate(targetCurrency);

        return Math.Round(amountUsd * rate, GetDecimalPlaces(targetCurrency));
    }

    public static decimal Convert(decimal amount, string sourceCurrency, string targetCurrency)
    {
        if (string.Equals(sourceCurrency, targetCurrency, StringComparison.OrdinalIgnoreCase))
        {
            return amount;
        }

        var amountUsd = ConvertToUsd(amount, sourceCurrency);
        return ConvertFromUsd(amountUsd, targetCurrency);
    }
}
