namespace Print2Pic.Tasks;

using System;
using System.IO;

/// <summary>
/// Diagnostics: every background-task code path runs inside the print system's
/// host process, so an unhandled exception (including races where the session
/// is torn down mid-call, e.g. 0x3E3 ERROR_OPERATION_ABORTED) would crash the
/// host and break printing for other queues. Everything is therefore wrapped
/// in Guard.Run and failures are written to a plain log file.
/// </summary>
internal static class Log
{
    private static readonly object SyncRoot = new();

    private static readonly string? MarkerDirectory = ResolveMarkerDirectory();

    /// <summary>
    /// The marker/log directory: the package's local state folder when package
    /// identity is available (the normal case for PSA tasks), falling back to
    /// %TEMP% for out-of-package debugging. null when nothing is writable.
    /// </summary>
    private static string? ResolveMarkerDirectory()
    {
        try
        {
            var local = Windows.Storage.ApplicationData.Current.LocalFolder.Path;
            return Path.Combine(local, "diagnostics");
        }
        catch
        {
            // No package identity (e.g. plain-process debugging).
        }

        try
        {
            return Path.Combine(Path.GetTempPath(), "Print2Pic");
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Crash-proof activation marker: written before any other logic so we can
    /// tell whether the print system activated the task at all, even when the
    /// .NET bootstrap or TEMP path is unavailable.
    /// </summary>
    public static void Marker(string name)
    {
        if (MarkerDirectory is null)
        {
            return;
        }

        try
        {
            Directory.CreateDirectory(MarkerDirectory);
            File.WriteAllText(
                Path.Combine(MarkerDirectory, name + ".txt"),
                DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff"));
        }
        catch
        {
        }
    }

    public static void Info(string message) => Write("INFO ", message);

    public static void Error(string message, Exception? exception = null)
    {
        Write("ERROR", exception is null ? message : $"{message}\n{exception}");
    }

    private static void Write(string level, string message)
    {
        if (MarkerDirectory is null)
        {
            return;
        }

        try
        {
            Directory.CreateDirectory(MarkerDirectory);
            lock (SyncRoot)
            {
                var logPath = Path.Combine(MarkerDirectory, "print2pic.log");

                // Rotate: keep the newest half when the log grows past 512 KB so
                // a long-lived printer installation never grows it unbounded.
                var logFile = new FileInfo(logPath);
                if (logFile.Exists && logFile.Length > 512 * 1024)
                {
                    var content = File.ReadAllLines(logPath);
                    File.WriteAllLines(logPath, content[(content.Length / 2)..]);
                }

                File.AppendAllText(
                    logPath,
                    $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{level}] {message}{Environment.NewLine}");
            }
        }
        catch
        {
            // Logging must never break a print job.
        }
    }
}

internal static class Guard
{
    public static void Run(Action action)
    {
        try
        {
            action();
        }
        catch (Exception error)
        {
            Log.Error("guarded call failed", error);
        }
    }
}
