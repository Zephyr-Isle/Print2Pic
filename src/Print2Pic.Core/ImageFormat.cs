namespace Print2Pic.Core;

/// <summary>
/// Image formats Print2Pic can write. The value list must stay in sync with the
/// OutputFileTypes declared in the package manifest ("png;jpg;tif").
/// </summary>
public enum ImageFormat
{
    Png,
    Jpeg,
    Tiff,
}

/// <summary>
/// Resolves a user-selected file extension (from the system "Save Print Output
/// As" dialog) to an image format.
/// </summary>
public static class FormatResolver
{
    public static ImageFormat? Resolve(string? extension)
    {
        if (string.IsNullOrEmpty(extension))
        {
            return null;
        }

        return extension.TrimStart('.').ToLowerInvariant() switch
        {
            "png" => ImageFormat.Png,
            "jpg" or "jpeg" => ImageFormat.Jpeg,
            "tif" or "tiff" => ImageFormat.Tiff,
            _ => null,
        };
    }
}
