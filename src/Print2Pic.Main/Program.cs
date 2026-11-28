namespace Print2Pic.Main;

using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Windows.ApplicationModel;

/// <summary>
/// The package entry application. Print2Pic has no traditional app window:
/// all work happens in the Print2Pic.Tasks WinRT component when a user prints.
/// Launching this entry (e.g. by clicking a completion toast) opens the
/// Windows printer settings, where the Print2Pic queue and its preferences
/// live - a sensible destination instead of a dead tile.
///
/// <c>Print2Pic.Main.exe --selftest</c> runs an in-package self-diagnostic:
/// component load, print-ticket resource strings and toast rendering, with
/// results in a message box and <c>%TEMP%\Print2Pic\selftest.txt</c>.
/// </summary>
internal static class Program
{
    private const string PrintersSettingsUri = "ms-settings:printers";

    public static void Main(string[] args)
    {
        if (args.Length > 0 && args[0].Equals("--selftest", StringComparison.OrdinalIgnoreCase))
        {
            RunSelfTest();
            return;
        }

        OpenPrinterSettings();
    }

    private static void OpenPrinterSettings()
    {
        try
        {
            using var process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = PrintersSettingsUri,
                    UseShellExecute = true,
                },
            };
            process.Start();
        }
        catch (Exception error)
        {
            // Nothing sensible to do without a settings UI; stay silent so a
            // toast click never produces an error dialog.
            _ = error;
        }
    }

    private static void RunSelfTest()
    {
        var results = new StringBuilder();
        var failures = 0;

        void FlushResults()
        {
            try
            {
                var dir = System.IO.Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Packages", "Print2Pic_smdwqgp30f87p", "LocalState", "diagnostics");
                System.IO.Directory.CreateDirectory(dir);
                System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "selftest.txt"), results.ToString());
            }
            catch
            {
            }
        }

        void Check(string name, Action action)
        {
            try
            {
                action();
                results.AppendLine($"PASS  {name}");
            }
            catch (Exception error)
            {
                failures++;
                results.AppendLine($"FAIL  {name}: {error.GetType().Name}: {error.Message}");
            }

            // Incremental flush: if a later check hangs, the file still shows
            // how far the selftest got.
            FlushResults();
        }

        try
        {
            results.AppendLine($"package: {AppInfo.Current.PackageFamilyName}");
            results.AppendLine($"aumid:   {AppInfo.Current.AppUserModelId}");
        }
        catch (Exception error)
        {
            results.AppendLine($"package identity: {error.GetType().Name}: {error.Message}");
        }

        results.AppendLine();
        FlushResults();

        Check("1. tasks component load (CsWinRT hosting deps)", () =>
        {
            // Force-loads Print2Pic.Tasks.dll + WinRT.Runtime + SDK projection.
            var instance = new Print2Pic.Tasks.VirtualPrinterWorkflowTask();
            _ = instance;
            var extension = new Print2Pic.Tasks.PrintSupportExtensionTask();
            _ = extension;
        });

        Check("2. PRI printer name (ms-resource resolution)", () =>
        {
            var map = Windows.ApplicationModel.Resources.Core.ResourceManager
                .Current.MainResourceMap.GetSubtree("resources");
            var value = map.GetValue("PrinterName").ValueAsString;
            if (string.IsNullOrWhiteSpace(value)) { throw new InvalidOperationException("PrinterName empty"); }
            results.AppendLine($"      PrinterName = {value}");
        });

        Check("3. PRI toast strings", () =>
        {
            var map = Windows.ApplicationModel.Resources.Core.ResourceManager
                .Current.MainResourceMap.GetSubtree("resources");
            var completed = map.GetValue("ToastCompletedBody").ValueAsString;
            var failed = map.GetValue("ToastFailedBody").ValueAsString;
            if (string.IsNullOrWhiteSpace(completed) || string.IsNullOrWhiteSpace(failed))
            {
                throw new InvalidOperationException("toast strings empty");
            }
            results.AppendLine($"      completed = {completed}");
            results.AppendLine($"      failed    = {failed}");
        });

        Check("4. toast rendering (informational, no activation)", () =>
        {
            var manager = Windows.ApplicationModel.AppInfo.Current;
            if (manager is null)
            {
                throw new InvalidOperationException("no package identity");
            }
            var xml = Windows.UI.Notifications.ToastNotificationManager
                .GetTemplateContent(Windows.UI.Notifications.ToastTemplateType.ToastText02);
            var textNodes = xml.GetElementsByTagName("text");
            textNodes[0].AppendChild(xml.CreateTextNode("Print2Pic selftest"));
            textNodes[1].AppendChild(xml.CreateTextNode("component + PRI + toast chain verified"));
            var toast = new Windows.UI.Notifications.ToastNotification(xml);
            Windows.UI.Notifications.ToastNotificationManager
                .CreateToastNotifier(manager.AppUserModelId).Show(toast);
        });

        var summary = $"Print2Pic selftest{(failures == 0 ? " PASSED" : $" FAILED ({failures})")}\n\n{results}";
        results.AppendLine();
        results.AppendLine($"PASSED: {4 - failures}/4");

        FlushResults();

        MessageBoxW(IntPtr.Zero, summary, "Print2Pic selftest", 0);
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int MessageBoxW(IntPtr hWnd, string text, string caption, uint type);
}
