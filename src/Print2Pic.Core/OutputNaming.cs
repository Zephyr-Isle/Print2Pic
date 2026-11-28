namespace Print2Pic.Core;

/// <summary>
/// Builds file names for multi-page output. Page 1 keeps the file name the user
/// picked in the "Save Print Output As" dialog; pages 2..N become siblings
/// named "&lt;base&gt;-&lt;page&gt;.&lt;ext&gt;" in the same folder, overwriting any
/// earlier output of the same document on a re-print.
/// </summary>
public static class OutputNaming
{
    public static string GetPageFileName(string originalFileName, int pageNumber)
    {
        ArgumentException.ThrowIfNullOrEmpty(originalFileName);
        ArgumentOutOfRangeException.ThrowIfLessThan(pageNumber, 1);

        if (pageNumber == 1)
        {
            return originalFileName;
        }

        var directory = Path.GetDirectoryName(originalFileName) ?? string.Empty;
        var baseName = Path.GetFileNameWithoutExtension(originalFileName);
        var extension = Path.GetExtension(originalFileName);
        return Path.Combine(directory, $"{baseName}-{pageNumber}{extension}");
    }
}
