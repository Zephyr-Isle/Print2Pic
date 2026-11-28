namespace Print2Pic.Tasks;

using System;
using System.IO;
using System.Threading.Tasks;
using Print2Pic.Core;
using Windows.Graphics.Printing.PrintTicket;
using Windows.Graphics.Printing.Workflow;
using Windows.Storage;
using Windows.Storage.Streams;

/// <summary>
/// Converts one print job (OXPS stream from the Windows print system) into
/// image files at the location the user chose in the "Save Print Output As"
/// dialog. Behavior summary:
/// - page 1 is written to the exact file the user picked;
/// - pages 2..N become "&lt;base&gt;-&lt;n&gt;.&lt;ext&gt;" siblings (PNG/JPEG), while
///   TIFF keeps every page as a frame inside the single picked file;
/// - if sibling files cannot be created (storage access denied), the first
///   page is still saved and the job completes successfully;
/// - a user cancel of the save dialog surfaces as CompleteJob(Canceled) by the
///   print system without this task ever being activated for a target file.
/// </summary>
internal static class JobProcessor
{
    private const string OxpsContentType = "application/oxps";
    private const string PdfContentType = "application/pdf";
    private const string PrintSchemaKeywordsNamespace =
        "http://schemas.microsoft.com/windows/2003/08/printing/printschemakeywords";
    private const string MicrosoftPdfKeywordsNamespace =
        "http://schemas.microsoft.com/windows/2015/02/printing/printschemakeywords/microsoftprinttopdf";

    /// <summary>Outcome of one processed print job, used for user feedback.</summary>
    /// <param name="Status">The completion status to report to the print system.</param>
    /// <param name="ImagesWritten">Number of image files actually written.</param>
    /// <param name="FolderPath">Folder that received the image files.</param>
    /// <param name="FailureReason">Short reason when Status is Failed, else null.</param>
    internal sealed record JobResult(
        PrintWorkflowSubmittedStatus Status,
        int ImagesWritten,
        string FolderPath,
        string? FailureReason)
    {
        public static JobResult Failed(string reason) => new(PrintWorkflowSubmittedStatus.Failed, 0, string.Empty, reason);
        public static JobResult Success(int images, string folder) => new(PrintWorkflowSubmittedStatus.Succeeded, images, folder, null);
    }

    public static async Task<JobResult> ProcessAsync(PrintWorkflowVirtualPrinterDataAvailableEventArgs args)
    {
        var configuration = args.Configuration;
        Log.Info($"job '{configuration.JobTitle}' from '{configuration.SourceAppDisplayName}' (session {configuration.SessionId})");

        var source = args.SourceContent;
        var contentType = source.ContentType;
        // Media types may carry parameters ("application/oxps; charset=...");
        // so compare on the bare type instead of the whole string.
        var bareType = contentType.Split(';')[0].Trim();
        var inputIsPdf = string.Equals(bareType, PdfContentType, StringComparison.OrdinalIgnoreCase);
        if (!inputIsPdf && !string.Equals(bareType, OxpsContentType, StringComparison.OrdinalIgnoreCase))
        {
            // The manifest pins PreferredInputFormat to application/oxps and
            // declares application/pdf as a passthrough format; treat anything
            // else as a system mismatch we cannot render.
            Log.Error($"unsupported source content type '{contentType}'");
            return JobResult.Failed($"unsupported input format '{contentType}'");
        }

        var targetFile = await args.GetTargetFileAsync();
        var targetName = targetFile.Path ?? targetFile.Name;
        var format = FormatResolver.Resolve(Path.GetExtension(targetName));
        if (format is null)
        {
            Log.Error($"target file '{targetName}' has an unsupported extension");
            return JobResult.Failed($"unsupported output extension '{Path.GetExtension(targetName)}'");
        }

        var printTicket = args.GetJobPrintTicket();
        var dpi = ReadDpi(printTicket);
        var grayscale = ReadGrayscale(printTicket);
        Log.Info($"target '{targetName}' format {format} dpi {dpi} grayscale {grayscale}");

        // PDF passthrough uses the documented GetContentFileAsync pattern: the
        // system materializes the spooled PDF into a temp file, avoiding a
        // full in-memory copy of large documents. The OXPS path converts into
        // a memory stream owned by the bridge. Whichever source fails before
        // the bridge exists is released by the finally below.
        InMemoryRandomAccessStream? pdfStream = null;
        PdfDocumentBridge? pdfDocument = null;
        try
        {
            if (inputIsPdf)
            {
                Log.Info("pdf passthrough input, skipping conversion");
                var passthroughFile = await source.GetContentFileAsync();
                pdfDocument = await PdfDocumentBridge.FromPassthroughFileAsync(passthroughFile);
            }
            else
            {
                pdfStream = new InMemoryRandomAccessStream();
                var converter = args.GetPdlConverter(PrintWorkflowPdlConversionType.XpsToPdf);
                await converter.ConvertPdlAsync(printTicket, source.GetInputStream(), pdfStream.GetOutputStreamAt(0));
                pdfStream.Seek(0);
                pdfDocument = await PdfDocumentBridge.FromOwnedMemoryAsync(pdfStream);
            }

            var pageCount = pdfDocument.PageCount;
            if (pageCount == 0)
            {
                Log.Error("document has zero pages");
                return JobResult.Failed("the document has no pages");
            }
            Log.Info($"{(inputIsPdf ? "passthrough PDF" : "converted OXPS to PDF")} with {pageCount} page(s)");

            await using var writer = new ImageFileWriter(targetFile, format.Value, pageCount);
            for (uint pageIndex = 0; pageIndex < pageCount; pageIndex++)
            {
                var pixels = await PdfPageRenderer.RenderAsync(pdfDocument.GetPage(pageIndex), dpi, keepAlpha: format == ImageFormat.Png);
                if (grayscale)
                {
                    PixelGrayscale.Apply(pixels.Buffer);
                }

                var written = await writer.WritePageAsync(pixels, (int)pageIndex + 1);
                if (!written)
                {
                    Log.Error("could not create sibling file for a page; keeping earlier page(s) only");
                    break;
                }
            }

            Log.Info($"job completed: {format}, {writer.PagesWritten} image(s), dpi {dpi}");
            return JobResult.Success(writer.PagesWritten, await FolderOfAsync(targetFile));
        }
        finally
        {
            pdfDocument?.Dispose();
            if (pdfDocument is null)
            {
                // Bridge never took ownership of the stream.
                pdfStream?.Dispose();
            }
        }

        static async Task<string> FolderOfAsync(StorageFile file)
        {
            try
            {
                var parent = await file.GetParentAsync();
                return parent?.Path ?? Path.GetDirectoryName(file.Path) ?? string.Empty;
            }
            catch
            {
                return Path.GetDirectoryName(file.Path) ?? string.Empty;
            }
        }
    }

    /// <summary>
    /// The PDC exposes resolution as a PageResolution feature; extract
    /// ResolutionX from the job ticket. The scored property lives under the
    /// print-schema keywords namespace when the PDC uses psk: options, and
    /// under the vendor namespace (the Microsoft Print to PDF keywords, as in
    /// our PDC) otherwise — try both. Range policy lives in
    /// <see cref="DpiPolicy"/> (Print2Pic.Core).
    /// </summary>
    internal static int ReadDpi(WorkflowPrintTicket printTicket)
    {
        try
        {
            var option = printTicket.PageResolutionFeature?.GetSelectedOption();
            if (option is null)
            {
                return DpiPolicy.Default;
            }

            foreach (var ns in new[] { PrintSchemaKeywordsNamespace, MicrosoftPdfKeywordsNamespace })
            {
                var value = option.GetScoredPropertyValue("ResolutionX", ns);
                if (value is not null)
                {
                    return DpiPolicy.Normalize(value.GetValueAsInteger());
                }
            }
        }
        catch (Exception error)
        {
            Log.Error("could not read page resolution from print ticket", error);
        }

        return DpiPolicy.Default;
    }

    /// <summary>True when the job ticket selects Grayscale or Monochrome output.</summary>
    internal static bool ReadGrayscale(WorkflowPrintTicket printTicket)
    {
        try
        {
            var option = printTicket.PageOutputColorFeature?.GetSelectedOption();
            var name = option?.Name ?? string.Empty;
            return name.EndsWith("Grayscale", StringComparison.OrdinalIgnoreCase)
                || name.EndsWith("Monochrome", StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception error)
        {
            Log.Error("could not read page output color from print ticket", error);
            return false;
        }
    }
}
