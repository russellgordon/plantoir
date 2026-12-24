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
        Save(window, Path.Combine(folder, name + ".png"));
    }

    /// <summary>As <see cref="IfAsked"/>, with a menu or a tooltip that is open over the window.</summary>
    public static void IfAskedWithWhatIsOverIt(AutomationElement window, string name)
    {
        if (Environment.GetEnvironmentVariable("PLANTOIR_UI_CAPTURE_DIR") is not { Length: > 0 } folder) return;
        Directory.CreateDirectory(folder);
        SaveWithWhatIsOverIt(window, Path.Combine(folder, name + ".png"));
    }

    /// <summary>The window, drawn by itself into <paramref name="path"/>, and its size in real pixels; null when it has gone.</summary>
    internal static System.Drawing.Size? Save(AutomationElement window, string path)
    {
        // This process is not DPI-aware, so the thread is, for the picture alone.
        IntPtr previous = SetThreadDpiAwarenessContext(new IntPtr(-4));
        try
        {
            IntPtr handle = window.Properties.NativeWindowHandle.Value;
            if (!GetWindowRect(handle, out var edges)) return null;
            using var bitmap = new System.Drawing.Bitmap(edges.Right - edges.Left, edges.Bottom - edges.Top);
            using (var graphics = System.Drawing.Graphics.FromImage(bitmap))
            {
                IntPtr drawing = graphics.GetHdc();
                bool drawn;
                try { drawn = PrintWindow(handle, drawing, WithItsFullContent); }
                finally { graphics.ReleaseHdc(drawing); }
                Assert.True(drawn, $"the window could not be drawn for the picture {path}");
            }
            bitmap.Save(path, System.Drawing.Imaging.ImageFormat.Png);
            return bitmap.Size;
        }
        finally { SetThreadDpiAwarenessContext(previous); }
    }

    /// <summary>
    /// The window's own rectangle of the screen into <paramref name="path"/>, and that
    /// rectangle in real pixels; null when it has gone. Only for what the window
    /// cannot draw itself: an open menu or a tooltip, each a window of its own over it.
    /// </summary>
    internal static System.Drawing.Rectangle? SaveWithWhatIsOverIt(AutomationElement window, string path)
    {
        IntPtr previous = SetThreadDpiAwarenessContext(new IntPtr(-4));
        try
        {
            if (!GetWindowRect(window.Properties.NativeWindowHandle.Value, out var edges)) return null;
            var box = System.Drawing.Rectangle.FromLTRB(edges.Left, edges.Top, edges.Right, edges.Bottom);
            using var bitmap = new System.Drawing.Bitmap(box.Width, box.Height);
            using (var graphics = System.Drawing.Graphics.FromImage(bitmap))
                graphics.CopyFromScreen(box.Left, box.Top, 0, 0, box.Size);
            bitmap.Save(path, System.Drawing.Imaging.ImageFormat.Png);
            return box;
        }
        finally { SetThreadDpiAwarenessContext(previous); }
    }
}
