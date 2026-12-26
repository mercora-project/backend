using Mercora.Application.Exports;
using Shouldly;

namespace Mercora.Application.Tests.Exports;

public class CsvFormattingHelperTests
{
    [Fact]
    public void Escape_handles_commas_quotes_newlines_and_nulls()
    {
        CsvFormattingHelper.Escape(null).ShouldBe(string.Empty);
        CsvFormattingHelper.Escape("").ShouldBe(string.Empty);
        CsvFormattingHelper.Escape("Plain").ShouldBe("Plain");
        CsvFormattingHelper.Escape("A, B").ShouldBe("\"A, B\"");
        CsvFormattingHelper.Escape("He said \"Hi\"").ShouldBe("\"He said \"\"Hi\"\"\"");
        CsvFormattingHelper.Escape("Line1\nLine2").ShouldBe("\"Line1\nLine2\"");
    }

    [Fact]
    public void JoinRow_formats_mixed_fields_cleanly()
    {
        var row = CsvFormattingHelper.JoinRow("1", "iPhone, 16 \"Pro\"", null, "AED");
        row.ShouldBe("1,\"iPhone, 16 \"\"Pro\"\"\",,AED");
    }
}
