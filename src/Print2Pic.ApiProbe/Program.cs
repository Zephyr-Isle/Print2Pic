namespace Print2Pic.ApiProbe;

using System;
using System.Linq;
using System.Reflection;

internal static class Program
{
    private static readonly string[] TargetTypeNames =
    {
        "Windows.Graphics.Printing.PrintTicket.WorkflowPrintTicket",
        "Windows.Graphics.Printing.PrintTicket.PrintTicketValue",
        "Windows.Graphics.Printing.PrintTicket.WorkflowPrintTicketValidationStatus",
        "Windows.Graphics.Printing.PrintTicket.PrintTicketCapabilities",
        "Windows.Graphics.Printing.Workflow.PrintWorkflowConfiguration",
        "Windows.Graphics.Printing.PrintSupport.PrintSupportExtensionSession",
        "Windows.Graphics.Printing.PrintSupport.PrintSupportExtensionTriggerDetails",
        "Windows.Graphics.Printing.PrintSupport.WorkflowPrintTicketValidationStatus",
        "Windows.Graphics.Printing.PrintSupport.PrintSupportPrintTicketValidationRequestedEventArgs",
        "Windows.Storage.StorageFile",
        "Windows.Storage.Streams.InMemoryRandomAccessStream",
        "Windows.Graphics.Imaging.PixelDataProvider",
        "Windows.Graphics.Imaging.BitmapAlphaMode",
        "Windows.Graphics.Imaging.BitmapPixelFormat",
        "Windows.Data.Pdf.PdfPageRotation",
    };

    private static void Main()
    {
        var targetAssembly = typeof(Windows.Graphics.Printing.PrintTicket.PrintTicketOption).Assembly;
        Console.WriteLine($"PROBE ASSEMBLY: {targetAssembly.FullName}");

        foreach (var name in TargetTypeNames)
        {
            var type = targetAssembly.GetType(name) ?? Type.GetType(name);
            Console.WriteLine();
            Console.WriteLine($"=== {name} {(type is null ? "NOT FOUND" : "===")}");
            if (type is null) continue;
            if (type.IsEnum)
            {
                Console.WriteLine($"  enum values: {string.Join(", ", Enum.GetNames(type))}");
                continue;
            }
            foreach (var p in type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static).OrderBy(p => p.Name))
            {
                Console.WriteLine($"  P {p.PropertyType.Name} {p.Name} {(p.CanWrite ? "{get;set;}" : "{get;}")}");
            }
            foreach (var m in type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly).OrderBy(m => m.Name))
            {
                if (m.IsSpecialName) continue;
                var pars = string.Join(", ", m.GetParameters().Select(q => $"{q.ParameterType.Name} {q.Name}"));
                Console.WriteLine($"  M {m.ReturnType.Name} {m.Name}({pars})");
            }
            foreach (var e in type.GetEvents(BindingFlags.Public | BindingFlags.Instance).OrderBy(e => e.Name))
            {
                Console.WriteLine($"  E {e.Name}");
            }
        }
    }
}
