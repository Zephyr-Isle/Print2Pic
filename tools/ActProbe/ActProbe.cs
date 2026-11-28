using System;
using System.Runtime.InteropServices;

class ActProbe
{
    [DllImport("kernel32", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern IntPtr LoadLibrary(string path);

    [DllImport("kernel32", SetLastError = true, CharSet = CharSet.Ansi)]
    static extern IntPtr GetProcAddress(IntPtr mod, string name);

    [DllImport("combase", CharSet = CharSet.Unicode)]
    static extern int WindowsCreateString(string src, int len, out IntPtr hstring);

    // DllGetActivationFactory(HSTRING classId, out IActivationFactory factory)
    delegate int DllGetActivationFactoryDelegate(IntPtr classId, out IntPtr factory);

    // IActivationFactory vtable: IUnknown(0..2) + IInspectable(3..5) + ActivateInstance(6)
    // int ActivateInstance(void** instance)
    delegate int ActivateInstanceDelegate(IntPtr thisPtr, out IntPtr instance);

    static void Main(string[] args)
    {
        var hostPath = args.Length > 0 ? args[0] : "WinRT.Host.dll";
        var classId = args.Length > 1 ? args[1] : "Print2Pic.Tasks.VirtualPrinterWorkflowTask";

        var mod = LoadLibrary(hostPath);
        Console.WriteLine($"LoadLibrary({hostPath}) = 0x{mod.ToInt64():X} err={Marshal.GetLastWin32Error()}");
        if (mod == IntPtr.Zero) return;

        var proc = GetProcAddress(mod, "DllGetActivationFactory");
        if (proc == IntPtr.Zero) { Console.WriteLine("DllGetActivationFactory NOT exported"); return; }

        var fn = Marshal.GetDelegateForFunctionPointer<DllGetActivationFactoryDelegate>(proc);
        var hr = WindowsCreateString(classId, classId.Length, out var hstr);
        var factoryPtr = IntPtr.Zero;
        hr = fn(hstr, out factoryPtr);
        Console.WriteLine($"DllGetActivationFactory({classId}) hr=0x{hr:X} factory=0x{factoryPtr.ToInt64():X}");
        if (hr != 0 || factoryPtr == IntPtr.Zero)
        {
            Console.WriteLine("factory unavailable; cannot test ActivateInstance");
            return;
        }

        // Call IActivationFactory.ActivateInstance via vtable slot 6.
        var vtbl = Marshal.ReadIntPtr(factoryPtr);
        var activatePtr = Marshal.ReadIntPtr(vtbl, 6 * IntPtr.Size);
        var activate = Marshal.GetDelegateForFunctionPointer<ActivateInstanceDelegate>(activatePtr);
        var instancePtr = IntPtr.Zero;
        try
        {
            var aiHr = activate(factoryPtr, out instancePtr);
            Console.WriteLine($"ActivateInstance hr=0x{aiHr:X} instance=0x{instancePtr.ToInt64():X}");
            if (aiHr == 0 && instancePtr != IntPtr.Zero)
            {
                Console.WriteLine("TASK INSTANTIATED SUCCESSFULLY - full load chain works");
                // Release the RCW-ish raw pointer via a Release call (vtable slot 2).
                var releasePtr = Marshal.ReadIntPtr(vtbl, 2 * IntPtr.Size);
                var release = Marshal.GetDelegateForFunctionPointer<ReleaseDelegate>(releasePtr);
                // Release on the FACTORY and the instance (through its own vtable).
                Marshal.Release(factoryPtr);
                var insVtbl = Marshal.ReadIntPtr(instancePtr);
                var insRelease = Marshal.GetDelegateForFunctionPointer<ReleaseDelegate>(Marshal.ReadIntPtr(insVtbl, 2 * IntPtr.Size));
                insRelease(instancePtr);
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"EXCEPTION during ActivateInstance: {ex.GetType().Name}: {ex.Message}");
        }
    }

    delegate uint ReleaseDelegate(IntPtr thisPtr);
}
