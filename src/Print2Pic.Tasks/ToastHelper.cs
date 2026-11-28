namespace Print2Pic.Tasks;

using System;
using System.Globalization;
using Windows.Data.Xml.Dom;
using Windows.UI.Notifications;

/// <summary>
/// Shows completion/failure toasts after a print job. In a full-trust
/// packaged task the toast is delivered under the package's AUMID, so the
/// notification appears with the Print2Pic identity and honors the user's
/// notification settings. Every failure path here is swallowed - a toast
/// must never break the print job.
/// </summary>
internal static class ToastHelper
{
    private const string BrandName = "Print2Pic";

    /// <summary>
    /// Background tasks have no CoreWindow, so view-bound resource contexts
    /// are unavailable; resolve strings from the "resources" subtree with a
    /// default context and fall back to the English literal on any failure.
    /// </summary>
    private static string Localize(string name, string fallback)
    {
        try
        {
            var map = Windows.ApplicationModel.Resources.Core.ResourceManager
                .Current.MainResourceMap.GetSubtree("resources");
            var candidate = map.GetValue(name, new Windows.ApplicationModel.Resources.Core.ResourceContext());
            var value = candidate?.ValueAsString;
            if (!string.IsNullOrWhiteSpace(value) && value != name)
            {
                return value;
            }
        }
        catch (Exception error)
        {
            Log.Error($"resource lookup for '{name}' failed", error);
        }

        return fallback;
    }

    /// <summary>Completion toast: "Saved N image(s) to folder".</summary>
    public static void NotifyCompleted(int imageCount, string folder)
    {
        var template = Localize("ToastCompletedBody", "Saved {0} image(s) to {1}");
        Show(title: BrandName, body: string.Format(CultureInfo.CurrentUICulture, template, imageCount, folder));
    }

    /// <summary>Failure toast: "Saving print output as images failed: reason".</summary>
    public static void NotifyFailed(string? reason)
    {
        var template = Localize("ToastFailedBody", "Saving print output as images failed: {0}");
        var detail = string.IsNullOrWhiteSpace(reason) ? "unknown error" : reason;
        Show(body: string.Format(CultureInfo.CurrentUICulture, template, detail));
    }

    private static void Show(string? title = null, string? body = null)
    {
        try
        {
            var aumid = Windows.ApplicationModel.AppInfo.Current.AppUserModelId;

            var xml = ToastNotificationManager.GetTemplateContent(ToastTemplateType.ToastText02);
            var textNodes = xml.GetElementsByTagName("text");
            textNodes[0].AppendChild(xml.CreateTextNode(title ?? BrandName));
            textNodes[1].AppendChild(xml.CreateTextNode(body ?? string.Empty));

            var toast = new ToastNotification(xml);
            ToastNotificationManager.CreateToastNotifier(aumid).Show(toast);
            Log.Info("toast shown");
        }
        catch (Exception error)
        {
            Log.Error("toast could not be shown", error);
        }
    }
}
