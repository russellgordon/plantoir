using System.Runtime.InteropServices;
using FlaUI.Core.AutomationElements;

namespace Plantoir.UiTests;

/// <summary>
/// With <c>PLANTOIR_UI_CAPTURE_DIR</c> set, a picture of ONE of the app's
/// windows; otherwise nothing. The window draws itself (<c>PrintWindow</c>), so
/// nothing over it, beside it or behind it can be in the picture.
/// </summary>
internal static class WindowPicture
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Edges { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr window, out Edges edges);

    [DllImport("user32.dll")]
    private static extern bool PrintWindow(IntPtr window, IntPtr drawing, uint flags);

    /// <summary>PW_RENDERFULLCONTENT: a WinUI window is black without it.</summary>
    private const uint WithItsFullContent = 2;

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
            IntPtr handle = window.Properties.NativeWindowHandle.Value;
            if (!GetWindowRect(handle, out var edges)) return;
            using var bitmap = new System.Drawing.Bitmap(edges.Right - edges.Left, edges.Bottom - edges.Top);
            using (var graphics = System.Drawing.Graphics.FromImage(bitmap))
            {
                IntPtr drawing = graphics.GetHdc();
                bool drawn;
                try { drawn = PrintWindow(handle, drawing, WithItsFullContent); }
                finally { graphics.ReleaseHdc(drawing); }
                Assert.True(drawn, $"the window could not be drawn for the picture {name}");
            }
            bitmap.Save(Path.Combine(folder, name + ".png"), System.Drawing.Imaging.ImageFormat.Png);
        }
        finally { SetThreadDpiAwarenessContext(previous); }
    }
}
