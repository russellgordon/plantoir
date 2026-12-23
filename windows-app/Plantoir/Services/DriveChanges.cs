using System;
using System.Runtime.InteropServices;

namespace Plantoir.Services;

/// <summary>
/// Hears a drive connected or disconnected (WM_DEVICECHANGE, which Windows
/// sends to every top-level window), so a deploy folder on it is looked at
/// again at once and never on a timer (#986; the mac's mount and unmount
/// notifications).
/// </summary>
internal static class DriveChanges
{
    private const uint WM_DEVICECHANGE = 0x0219;
    private const long DBT_DEVICEARRIVAL = 0x8000;
    private const long DBT_DEVICEREMOVECOMPLETE = 0x8004;
    private const int DBT_DEVTYP_VOLUME = 2;

    /// <summary>A drive, a mapped network drive included, came or went. Raised on the window's thread.</summary>
    public static event Action? Changed;

    private delegate IntPtr SubclassProc(IntPtr hWnd, uint message, IntPtr wParam, IntPtr lParam,
                                         UIntPtr id, UIntPtr data);

    // Kept alive for the life of the process: the native side holds a pointer to it.
    private static readonly SubclassProc Proc = OnMessage;

    [DllImport("comctl32.dll", SetLastError = true)]
    private static extern bool SetWindowSubclass(IntPtr hWnd, SubclassProc proc, UIntPtr id, UIntPtr data);

    [DllImport("comctl32.dll")]
    private static extern IntPtr DefSubclassProc(IntPtr hWnd, uint message, IntPtr wParam, IntPtr lParam);

    /// <summary>Listen on one window. Harmless when it cannot: the window coming to the front looks again too.</summary>
    public static void Watch(IntPtr hWnd)
    {
        try { SetWindowSubclass(hWnd, Proc, (UIntPtr)0x504D, UIntPtr.Zero); } catch { }
    }

    private static IntPtr OnMessage(IntPtr hWnd, uint message, IntPtr wParam, IntPtr lParam, UIntPtr id, UIntPtr data)
    {
        // DEV_BROADCAST_HDR: the size, then the kind of device.
        if (message == WM_DEVICECHANGE && ((long)wParam is DBT_DEVICEARRIVAL or DBT_DEVICEREMOVECOMPLETE)
            && lParam != IntPtr.Zero && Marshal.ReadInt32(lParam, 4) == DBT_DEVTYP_VOLUME)
        {
            // Nothing may be thrown through a window procedure.
            try { Changed?.Invoke(); }
            catch (Exception ex) { App.LogDiagnostic($"Looking at the deploy folders after a drive changed: {ex.Message}"); }
        }
        return DefSubclassProc(hWnd, message, wParam, lParam);
    }
}
