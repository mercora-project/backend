using Mercora.Domain.Common;
using Shouldly;

namespace Mercora.Domain.Tests.Common;

public class ExchangeRateHelperTests
{
    [Theory]
    [InlineData("KWD", 3)]
    [InlineData("BHD", 3)]
    [InlineData("OMR", 3)]
    [InlineData("kwd", 3)]
    [InlineData("AED", 2)]
    [InlineData("SAR", 2)]
    [InlineData("QAR", 2)]
    [InlineData("USD", 2)]
    [InlineData("EGP", 2)]
    public void GetDecimalPlaces_returns_currency_specific_precision(string currency, int expected)
    {
        ExchangeRateHelper.GetDecimalPlaces(currency).ShouldBe(expected);
    }

    [Theory]
    [InlineData("KWD", 10.1234, 10.123)]
    [InlineData("BHD", 10.1236, 10.124)]
    [InlineData("OMR", 10.1234, 10.123)]
    [InlineData("AED", 10.1236, 10.12)]
    [InlineData("SAR", 10.126, 10.13)]
    public void ConvertFromUsd_rounds_using_target_currency_precision(string currency, decimal usdAmount, decimal expected)
    {
        var result = ExchangeRateHelper.ConvertFromUsd(usdAmount, currency, customFxRate: 1m);

        result.ShouldBe(expected);
    }

    [Fact]
    public void Convert_from_usd_to_kwd_preserves_three_decimal_places()
    {
        var converted = ExchangeRateHelper.Convert(100m, "USD", "KWD");

        converted.ShouldBe(Math.Round(100m * 0.307000m, 3));
    }

    [Fact]
    public void ConvertToUsd_always_rounds_to_two_decimals()
    {
        var usd = ExchangeRateHelper.ConvertToUsd(1.234m, "KWD", customFxRate: 0.307m);

        usd.ShouldBe(Math.Round(1.234m / 0.307m, 2));
    }
}
