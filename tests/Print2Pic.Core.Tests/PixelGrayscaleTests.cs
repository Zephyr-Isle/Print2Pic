namespace Print2Pic.Core.Tests;

using Print2Pic.Core;
using Xunit;

public class PixelGrayscaleTests
{
    [Fact]
    public void ConvertsColorsUsingBt601Luminance()
    {
        // One pixel: B=0, G=255, R=0, A=255 (pure green).
        var pixels = new byte[] { 0, 255, 0, 255 };
        PixelGrayscale.Apply(pixels);
        // 114*0 + 587*255 + 299*0 = 149685 / 1000 = 149
        Assert.Equal((byte)149, pixels[0]);
        Assert.Equal((byte)149, pixels[1]);
        Assert.Equal((byte)149, pixels[2]);
        Assert.Equal((byte)255, pixels[3]);
    }

    [Fact]
    public void LeavesWhiteAndBlackUnchanged()
    {
        var pixels = new byte[] { 255, 255, 255, 255, 0, 0, 0, 255 };
        PixelGrayscale.Apply(pixels);
        Assert.Equal((byte)255, pixels[0]);
        Assert.Equal((byte)0, pixels[4]);
    }

    [Fact]
    public void HandlesTrailingIncompletePixel()
    {
        var pixels = new byte[] { 255, 255, 255, 255, 10, 20, 30 };
        PixelGrayscale.Apply(pixels);
        Assert.Equal((byte)255, pixels[0]);
        // Trailing bytes are ignored without throwing.
        Assert.Equal((byte)10, pixels[4]);
    }

    [Fact]
    public void ThrowsOnNull()
    {
        Assert.Throws<ArgumentNullException>(() => PixelGrayscale.Apply(null!));
    }
}
