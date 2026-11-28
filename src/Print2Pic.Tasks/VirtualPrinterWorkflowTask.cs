namespace Print2Pic.Tasks;

using System;
using Windows.ApplicationModel.Background;
using Windows.Graphics.Printing.Workflow;

/// <summary>
/// windows.printSupportVirtualPrinterWorkflow background task: the entry point
/// the print system activates whenever a user prints to the Print2Pic queue.
/// </summary>
public sealed class VirtualPrinterWorkflowTask : IBackgroundTask
{
    public void Run(IBackgroundTaskInstance instance)
    {
        Log.Marker("workflow-task-activated");
        var deferral = instance.GetDeferral();
        Guard.Run(() => instance.Canceled += (_, _) => Guard.Run(deferral.Complete));

        Guard.Run(() =>
        {
            var session = (instance.TriggerDetails as PrintWorkflowVirtualPrinterTriggerDetails)?.VirtualPrinterSession;
            if (session is null)
            {
                Log.Error("workflow task activated without a virtual printer session");
                deferral.Complete();
                return;
            }

            // One job per activation; the deferral is completed when the job
            // finishes (successfully or not) inside HandleJobAsync.
            session.VirtualPrinterDataAvailable += (sender, eventArgs) =>
                _ = HandleJobAsync(eventArgs, deferral);
            session.Start();
            Log.Info("virtual printer session started");
        });
    }

    private static async Task HandleJobAsync(PrintWorkflowVirtualPrinterDataAvailableEventArgs args, BackgroundTaskDeferral deferral)
    {
        var status = PrintWorkflowSubmittedStatus.Failed;
        try
        {
            var result = await JobProcessor.ProcessAsync(args);
            status = result.Status;

            // User feedback: the print system shows no UI of its own for this
            // queue, so the toast is the only signal that images were written
            // (or why saving failed).
            if (result.Status == PrintWorkflowSubmittedStatus.Succeeded)
            {
                ToastHelper.NotifyCompleted(result.ImagesWritten, result.FolderPath);
            }
            else
            {
                ToastHelper.NotifyFailed(result.FailureReason);
            }
        }
        catch (Exception error)
        {
            Log.Error("print job failed", error);
            ToastHelper.NotifyFailed(error.Message);
        }
        finally
        {
            Guard.Run(() => args.CompleteJob(status));
            deferral.Complete();
        }
    }
}
