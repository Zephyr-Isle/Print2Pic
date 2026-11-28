namespace Print2Pic.Core;

/// <summary>
/// In-place grayscale conversion for Bgra8 pixel buffers, used when the print
/// ticket requests Grayscale or Monochrome output.
/// </summary>
public static class PixelGrayscale
{
    /// <summary>ITU-R BT.601 luminance weights for Bgra8 (B,G,R,A byte order).</summary>
    public static void Apply(byte[] bgraPixels)
    {
        ArgumentNullException.ThrowIfNull(bgraPixels);

        for (var i = 0; i + 3 < bgraPixels.Length; i += 4)
        {
            var luminance = (byte)((bgraPixels[i] * 114 + bgraPixels[i + 1] * 587 + bgraPixels[i + 2] * 299) / 1000);
            bgraPixels[i] = luminance;
            bgraPixels[i + 1] = luminance;
            bgraPixels[i + 2] = luminance;
        }
    }
}
