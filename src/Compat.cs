using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

// Small helpers that .NET Framework 4.8 does not have on its own.
public static class Compat
{
    public static string ProcessPath
    {
        get
        {
            try { return Process.GetCurrentProcess().MainModule.FileName; }
            catch { return System.Reflection.Assembly.GetEntryAssembly()?.Location ?? ""; }
        }
    }

    [DllImport("user32.dll")]
    static extern bool SetProcessDPIAware();

    [DllImport("user32.dll")]
    static extern IntPtr SetProcessDpiAwarenessContext(IntPtr value);

    // -4 = DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2
    public static void SetDpiAware()
    {
        try { if (SetProcessDpiAwarenessContext(new IntPtr(-4)) != IntPtr.Zero) return; } catch { }
        try { SetProcessDPIAware(); } catch { }
    }

    public static System.Threading.Tasks.Task WaitForExitAsync(Process p)
    {
        var tcs = new System.Threading.Tasks.TaskCompletionSource<bool>();
        p.EnableRaisingEvents = true;
        p.Exited += (s, e) => tcs.TrySetResult(true);
        if (p.HasExited) tcs.TrySetResult(true);
        return tcs.Task;
    }

    public static void KillTree(Process p)
    {
        try { if (!p.HasExited) p.Kill(); } catch { }
    }
}
