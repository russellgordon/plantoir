using System.Runtime.InteropServices;
using FlaUI.Core.AutomationElements;

namespace Plantoir.UiTests;

/// <summary>With <c>PLANTOIR_UI_CAPTURE_DIR</c> set, a picture of ONE of the app's windows, never the screen; otherwise nothing.</summary>
internal static class WindowPicture
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Edges { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr window, out Edges edges);

    [DllImport("user32.dll")]
    private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);

    public static void IfAsked(AutomationElement window, string name)
    {
        if (Environment.GetEnvironmentVariable("PLANTOIR_UI_CAPTURE_DIR") is not { Length: > 0 } folder) return;
        Directory.CreateDirectory(folder);
        // This process is not DPI-aware, so the thread is, for the picture alone.
        IntPtr previous = SetThreadDpiAwarenessContext(new IntPtr(-4));
        try
        {
            if (!GetWindowRect(window.Properties.NativeWindowHandle.Value, out var edges)) return;
            using var bitmap = new System.Drawing.Bitmap(edges.Right - edges.Left, edges.Bottom - edges.Top);
            using (var graphics = System.Drawing.Graphics.FromImage(bitmap))
                graphics.CopyFromScreen(edges.Left, edges.Top, 0, 0, bitmap.Size);
            bitmap.Save(Path.Combine(folder, name + ".png"), System.Drawing.Imaging.ImageFormat.Png);
        }
        finally { SetThreadDpiAwarenessContext(previous); }
    }
}
