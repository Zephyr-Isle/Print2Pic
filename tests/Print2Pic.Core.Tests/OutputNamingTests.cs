namespace Print2Pic.Core.Tests;

using Print2Pic.Core;
using Xunit;

public class OutputNamingTests
{
    [Theory]
    [InlineData("report.png", 1, "report.png")]
    [InlineData("report.png", 2, "report-2.png")]
    [InlineData("report.png", 10, "report-10.png")]
    [InlineData("my photo.jpg", 3, "my photo-3.jpg")]
    [InlineData("noext", 2, "noext-2")]
    public void PageFileNameBuildsNumberedSiblings(string original, int page, string expected)
    {
        Assert.Equal(expected, OutputNaming.GetPageFileName(original, page));
    }

    [Fact]
    public void PageFileNameKeepsDirectory()
    {
        var original = Path.Combine("C:", "out", "doc.png");
        var result = OutputNaming.GetPageFileName(original, 2);
        Assert.StartsWith(Path.Combine("C:", "out"), result);
        Assert.EndsWith("doc-2.png", result, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("", 1)]
    [InlineData("a.png", 0)]
    public void RejectsInvalidInput(string original, int page)
    {
        Assert.ThrowsAny<ArgumentException>(() => OutputNaming.GetPageFileName(original, page));
    }
}
