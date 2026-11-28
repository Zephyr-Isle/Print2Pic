namespace Print2Pic.Tasks;

using System;
using System.Threading.Tasks;
using Windows.Data.Pdf;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

/// <summary>
/// Renders PDF pages (produced from the job's OXPS data) into Bgra8 pixel
/// buffers at the requested DPI. The 26100-era PdfPageRenderOptions has no Dpi
/// property, so the destination size is computed from the page size in DIPs
/// (96 per inch).
/// </summary>
internal static class PdfPageRenderer
{
    public static async Task<RenderedPage> RenderAsync(PdfPage page, int dpi, bool keepAlpha)
    {
        ArgumentNullException.ThrowIfNull(page);

        var size = page.Size;
        var destinationWidth = ToDestinationSize(size.Width, dpi);
        var destinationHeight = ToDestinationSize(size.Height, dpi);

        var options = new PdfPageRenderOptions
        {
            DestinationWidth = destinationWidth,
            DestinationHeight = destinationHeight,
            // JPEG/TIFF have no alpha channel; flatten onto white instead.
            BackgroundColor = keepAlpha
                ? new global::Windows.UI.Color { A = 0x00 }
                : new global::Windows.UI.Color { A = 0xFF, R = 0xFF, G = 0xFF, B = 0xFF },
            // Perf: the intermediate stream is only decoded straight back into
            // pixel data, so JPEG/TIFF pages use a BMP intermediate (no deflate
            // round-trip). PNG pages keep the PNG intermediate to preserve
            // transparency for the Straight alpha pass-through.
            BitmapEncoderId = keepAlpha ? Guid.Empty : BitmapEncoder.BmpEncoderId,
        };

        using var rendered = new InMemoryRandomAccessStream();
        try
        {
            await page.RenderToStreamAsync(rendered, options);
        }
        catch (Exception error)
        {
            // If the PDF renderer rejects the BMP intermediate, fall back to
            // the explicit PNG encoder rather than failing the whole job
            // (Guid.Empty is not guaranteed to mean "default").
            Log.Error("render with BMP intermediate failed; retrying with PNG encoder", error);
            rendered.Size = 0;
            rendered.Seek(0);
            options.BitmapEncoderId = BitmapEncoder.PngEncoderId;
            await page.RenderToStreamAsync(rendered, options);
        }

        rendered.Seek(0);

        var decoder = await BitmapDecoder.CreateAsync(rendered);
        var provider = await decoder.GetPixelDataAsync(
            BitmapPixelFormat.Bgra8,
            keepAlpha ? BitmapAlphaMode.Straight : BitmapAlphaMode.Ignore,
            new BitmapTransform(),
            ExifOrientationMode.IgnoreExifOrientation,
            ColorManagementMode.DoNotColorManage);

        return new RenderedPage(
            provider.DetachPixelData(),
            decoder.OrientedPixelWidth,
            decoder.OrientedPixelHeight,
            dpi);
    }

    private static uint ToDestinationSize(double sizeInDips, int dpi)
    {
        var scaled = (uint)Math.Clamp((long)Math.Round(sizeInDips * dpi / 96.0), 1, int.MaxValue);
        return scaled;
    }
}

/// <summary>A rendered page: Bgra8 pixels plus encoding metadata.</summary>
internal sealed record RenderedPage(byte[] Buffer, uint Width, uint Height, double Dpi);
