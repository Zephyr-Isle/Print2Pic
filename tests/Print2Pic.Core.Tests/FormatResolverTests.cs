namespace Print2Pic.Core.Tests;

using Print2Pic.Core;
using Xunit;

public class FormatResolverTests
{
    [Theory]
    [InlineData(".png", ImageFormat.Png)]
    [InlineData("png", ImageFormat.Png)]
    [InlineData(".PNG", ImageFormat.Png)]
    [InlineData(".jpg", ImageFormat.Jpeg)]
    [InlineData(".jpeg", ImageFormat.Jpeg)]
    [InlineData(".tif", ImageFormat.Tiff)]
    [InlineData(".tiff", ImageFormat.Tiff)]
    public void ResolvesSupportedExtensions(string extension, ImageFormat expected)
    {
        Assert.Equal(expected, FormatResolver.Resolve(extension));
    }

    [Theory]
    [InlineData(".pdf")]
    [InlineData(".ps")]
    [InlineData("")]
    [InlineData(null)]
    public void ReturnsNullForUnsupportedExtensions(string? extension)
    {
        Assert.Null(FormatResolver.Resolve(extension));
    }
}
