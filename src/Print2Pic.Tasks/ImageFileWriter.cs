namespace Print2Pic.Tasks;

using System;
using System.IO;
using System.Threading.Tasks;
using Print2Pic.Core;
using Windows.Foundation;
using Windows.Graphics.Imaging;
using Windows.Storage;
using Windows.Storage.Streams;

/// <summary>
/// Streams rendered pages into the target file(s).
/// </summary>
/// <remarks>
/// TIFF output keeps all pages as frames of the single file the user picked.
/// PNG/JPEG write one image per page: page 1 to the picked file, pages 2..N to
/// sibling files. Sibling creation can fail (e.g. a folder the package cannot
/// write); that is reported per page so the job can still complete with the
/// pages it managed to save instead of failing outright.
/// </remarks>
internal sealed class ImageFileWriter : IAsyncDisposable
{
    private readonly StorageFile targetFile;
    private readonly ImageFormat format;
    private readonly uint totalPages;
    private StorageFolder? siblingFolder;
    private bool siblingFolderProbeFailed;
    private BitmapEncoder? multiFrameEncoder;
    private IRandomAccessStream? multiFrameStream;
    private bool tiffCompleted;

    /// <summary>Number of image files successfully written so far.</summary>
    public int PagesWritten { get; private set; }

    public ImageFileWriter(StorageFile targetFile, ImageFormat format, uint totalPages)
    {
        this.targetFile = targetFile ?? throw new ArgumentNullException(nameof(targetFile));
        this.format = format;
        this.totalPages = totalPages;
    }

    /// <summary>
    /// Writes one page. Returns false only when a required sibling file could
    /// not be created; page 1 failures throw because the user explicitly chose
    /// that file and the job must not silently claim success.
    /// </summary>
    public async Task<bool> WritePageAsync(RenderedPage page, int pageNumber)
    {
        return format switch
        {
            ImageFormat.Tiff => await WriteTiffFrameAsync(page, pageNumber),
            _ => await WriteSingleImageAsync(page, pageNumber),
        };
    }

    public async ValueTask DisposeAsync()
    {
        if (multiFrameEncoder is not null)
        {
            if (tiffCompleted)
            {
                // FlushAsync commits the TIFF container; safe to call again.
                try
                {
                    await multiFrameEncoder.FlushAsync();
                }
                catch (Exception error)
                {
                    Log.Error("tiff encoder flush failed", error);
                }
            }
            else
            {
                // The job failed mid-TIFF: truncate the target file instead of
                // leaving a half-written container that looks like valid output.
                Log.Error("tiff incomplete; truncating target file");
                Guard.Run(() => multiFrameStream!.Size = 0);
            }

            multiFrameEncoder = null;
        }

        multiFrameStream?.Dispose();
        multiFrameStream = null;
        await Task.CompletedTask;
    }

    private async Task<bool> WriteTiffFrameAsync(RenderedPage page, int pageNumber)
    {
        var (encoder, stream) = await EnsureTiffEncoderAsync();
        encoder.SetPixelData(
            BitmapPixelFormat.Bgra8,
            BitmapAlphaMode.Ignore,
            page.Width,
            page.Height,
            page.Dpi,
            page.Dpi,
            page.Buffer);

        if (pageNumber < (int)totalPages)
        {
            await encoder.GoToNextFrameAsync();
        }
        else
        {
            await encoder.FlushAsync();
            tiffCompleted = true;
            PagesWritten++;
            stream.Dispose();
            multiFrameStream = null;
            multiFrameEncoder = null;
        }

        return true;
    }

    private async Task<(BitmapEncoder Encoder, IRandomAccessStream Stream)> EnsureTiffEncoderAsync()
    {
        if (multiFrameEncoder is not null)
        {
            return (multiFrameEncoder, multiFrameStream!);
        }

        var stream = await targetFile.OpenAsync(FileAccessMode.ReadWrite);
        stream.Size = 0;
        multiFrameStream = stream;
        multiFrameEncoder = await CreateEncoderAsync(BitmapEncoder.TiffEncoderId, stream);
        return (multiFrameEncoder, stream);
    }

    private async Task<bool> WriteSingleImageAsync(RenderedPage page, int pageNumber)
    {
        var file = pageNumber == 1
            ? targetFile
            : await GetSiblingFileAsync(pageNumber);
        if (file is null)
        {
            return false;
        }

        using var stream = await file.OpenAsync(FileAccessMode.ReadWrite);
        stream.Size = 0;
        var encoder = await CreateEncoderAsync(EncoderIdFor(format), stream);
        encoder.SetPixelData(
            BitmapPixelFormat.Bgra8,
            format == ImageFormat.Png ? BitmapAlphaMode.Straight : BitmapAlphaMode.Ignore,
            page.Width,
            page.Height,
            page.Dpi,
            page.Dpi,
            page.Buffer);
        await encoder.FlushAsync();
        PagesWritten++;
        return true;
    }

    /// <summary>
    /// Creates an encoder with format-specific tuning (JPEG quality, TIFF LZW
    /// compression). If the platform rejects the options, falls back to
    /// defaults so a job never fails over a metadata type mismatch.
    /// </summary>
    private async Task<BitmapEncoder> CreateEncoderAsync(Guid encoderId, IRandomAccessStream stream)
    {
        IReadOnlyDictionary<string, BitmapTypedValue>? options = encoderId switch
        {
            var id when id == BitmapEncoder.JpegEncoderId => new Dictionary<string, BitmapTypedValue>
            {
                // 0.0-1.0; the WIC default compresses noticeably harder.
                ["ImageQuality"] = new BitmapTypedValue(0.9f, PropertyType.Single),
            },
            var id when id == BitmapEncoder.TiffEncoderId => new Dictionary<string, BitmapTypedValue>
            {
                // WIC default is uncompressed - ~35 MB per A4 page at 300 DPI.
                // LZW is lossless and shrinks output by an order of magnitude.
                ["TiffCompressionMethod"] = new BitmapTypedValue((byte)3, PropertyType.UInt8), // LZW
            },
            _ => null,
        };

        if (options is not null)
        {
            try
            {
                return await BitmapEncoder.CreateAsync(encoderId, stream, options);
            }
            catch (Exception error)
            {
                Log.Error("encoder options rejected; falling back to defaults", error);
            }
        }

        return await BitmapEncoder.CreateAsync(encoderId, stream);
    }

    private async Task<StorageFile?> GetSiblingFileAsync(int pageNumber)
    {
        if (siblingFolderProbeFailed)
        {
            return null;
        }

        try
        {
            siblingFolder ??= await targetFile.GetParentAsync();
            var name = OutputNaming.GetPageFileName(targetFile.Name, pageNumber);
            return await siblingFolder.CreateFileAsync(name, CreationCollisionOption.ReplaceExisting);
        }
        catch (Exception error)
        {
            siblingFolderProbeFailed = true;
            Log.Error($"cannot create sibling file for page {pageNumber}", error);
            return null;
        }
    }

    private static Guid EncoderIdFor(ImageFormat format) => format switch
    {
        ImageFormat.Png => BitmapEncoder.PngEncoderId,
        ImageFormat.Jpeg => BitmapEncoder.JpegEncoderId,
        ImageFormat.Tiff => BitmapEncoder.TiffEncoderId,
        _ => throw new ArgumentOutOfRangeException(nameof(format), format, "Unsupported image format."),
    };
}
