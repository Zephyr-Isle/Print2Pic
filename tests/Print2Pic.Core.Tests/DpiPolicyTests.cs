namespace Print2Pic.Core.Tests;

using Print2Pic.Core;
using Xunit;

public class DpiPolicyTests
{
    [Theory]
    [InlineData(96)]
    [InlineData(150)]
    [InlineData(300)]
    [InlineData(600)]
    [InlineData(72)]
    [InlineData(1200)]
    public void InRangeValuesPassThrough(int dpi)
    {
        Assert.Equal(dpi, DpiPolicy.Normalize(dpi));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-300)]
    [InlineData(71)]
    [InlineData(1201)]
    [InlineData(99999)]
    public void OutOfRangeValuesFallBackToDefault(int dpi)
    {
        Assert.Equal(DpiPolicy.Default, DpiPolicy.Normalize(dpi));
    }

    [Fact]
    public void DefaultIs300()
    {
        Assert.Equal(300, DpiPolicy.Default);
        Assert.Equal(300, DpiPolicy.Normalize(0));
    }

    [Fact]
    public void BoundsAreInclusive()
    {
        Assert.Equal(DpiPolicy.Minimum, DpiPolicy.Normalize(DpiPolicy.Minimum));
        Assert.Equal(DpiPolicy.Maximum, DpiPolicy.Normalize(DpiPolicy.Maximum));
    }
}
