namespace Print2Pic.Tasks;

using System;
using Windows.ApplicationModel.Background;
using Windows.Graphics.Printing.PrintSupport;

/// <summary>
/// Minimal windows.printSupportExtension background task.
/// </summary>
/// <remarks>
/// The print system requires this extension to be declared and functional even
/// though Print2Pic needs no ticket validation of its own: without it the
/// printer installs but every print job fails at runtime. We accept every
/// ticket as resolved. All work is exception-guarded; the deferral is completed
/// on cancellation, where a session teardown race can otherwise crash the host.
/// </remarks>
public sealed class PrintSupportExtensionTask : IBackgroundTask
{
    public void Run(IBackgroundTaskInstance instance)
    {
        Log.Marker("extension-task-activated");
        var deferral = instance.GetDeferral();
        Guard.Run(() => instance.Canceled += (_, _) => Guard.Run(deferral.Complete));

        Guard.Run(() =>
        {
            var session = (instance.TriggerDetails as PrintSupportExtensionTriggerDetails)?.Session;
            if (session is null)
            {
                Log.Error("extension task activated without a session");
                deferral.Complete();
                return;
            }

            session.PrintTicketValidationRequested += (_, args) => Guard.Run(() =>
            {
                using (args.GetDeferral())
                {
                    args.SetPrintTicketValidationStatus(WorkflowPrintTicketValidationStatus.Resolved);
                }
            });

            session.Start();
            Log.Info("print support extension session started");
        });
    }
}
