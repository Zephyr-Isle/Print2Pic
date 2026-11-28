namespace Print2Pic.Tasks;

using System;
using System.Threading.Tasks;
using Windows.Data.Pdf;
using Windows.Storage;
using Windows.Storage.Streams;

/// <summary>
/// Owns a PdfDocument plus its backing source (memory stream or temp file) so
/// both are released together; PdfDocument requires its source to stay alive
/// for the document's lifetime.
/// </summary>
internal sealed class PdfDocumentBridge : IDisposable, IAsyncDisposable
{
    private readonly InMemoryRandomAccessStream? stream;
    private readonly StorageFile? tempFile;

    private PdfDocumentBridge(PdfDocument document, InMemoryRandomAccessStream? stream, StorageFile? tempFile)
    {
        Document = document;
        this.stream = stream;
        this.tempFile = tempFile;
    }

    public PdfDocument Document { get; }

    public uint PageCount => Document.PageCount;

    public PdfPage GetPage(uint index) => Document.GetPage(index);

    /// <summary>
    /// Wraps an already-converted PDF held in a memory stream we own. The
    /// bridge takes ownership and disposes the stream with the document.
    /// </summary>
    public static async Task<PdfDocumentBridge> FromOwnedMemoryAsync(InMemoryRandomAccessStream owned)
    {
        var document = await PdfDocument.LoadFromStreamAsync(owned);
        return new PdfDocumentBridge(document, owned, null);
    }

    /// <summary>
    /// Documented v4 pattern for passthrough PDF input: the system copies the
    /// spooled PDF into a temp StorageFile, which is loaded from disk instead
    /// of buffering the whole document in memory. The temp file is deleted on
    /// disposal.
    /// </summary>
    public static async Task<PdfDocumentBridge> FromPassthroughFileAsync(StorageFile passthroughFile)
    {
        var document = await PdfDocument.LoadFromFileAsync(passthroughFile);
        return new PdfDocumentBridge(document, null, passthroughFile);
    }

    public void Dispose()
    {
        stream?.Dispose();
        if (tempFile is not null)
        {
            try
            {
                tempFile.DeleteAsync(StorageDeleteOption.PermanentDelete).AsTask().GetAwaiter().GetResult();
            }
            catch (Exception error)
            {
                Log.Error("passthrough temp file could not be deleted", error);
            }
        }
    }

    public ValueTask DisposeAsync()
    {
        Dispose();
        return ValueTask.CompletedTask;
    }
}
