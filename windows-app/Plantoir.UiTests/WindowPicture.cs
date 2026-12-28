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
        using var bitmap = Of(window);
        bitmap?.Save(Path.Combine(folder, name + ".png"), System.Drawing.Imaging.ImageFormat.Png);
    }

    /// <summary>How many of the window's pixels are <paramref name="colour"/>, within a hair of it, or exactly with 0 for <paramref name="within"/>.</summary>
    public static int Pixels(AutomationElement window, System.Drawing.Color colour, int within = Hair)
    {
        using var bitmap = Of(window);
        return bitmap is null ? 0 : Pixels(bitmap, new System.Drawing.Rectangle(0, 0, bitmap.Width, bitmap.Height), colour, within);
    }

    /// <summary>
    /// The same in a bar's sign alone: from inside the bar's edge to its first
    /// words. The edge is left out because a contrast theme draws it in the
    /// window-text colour, which would pass for a sign.
    /// As shares of the window, since the picture and the screen's own places
    /// may be at different scales.
    /// </summary>
    public static int PixelsInTheSignOf(AutomationElement window, AutomationElement bar, System.Drawing.Color colour)
    {
        var words = bar.FindFirstDescendant(cf => cf.ByControlType(FlaUI.Core.Definitions.ControlType.Text));
        using var bitmap = Of(window);
        if (words is null || bitmap is null) return 0;
        var whole = window.BoundingRectangle;
        var around = bar.BoundingRectangle;
        int Across(int place) => (int)((long)(place - whole.Left) * bitmap.Width / whole.Width);
        int Down(int place) => (int)((long)(place - whole.Top) * bitmap.Height / whole.Height);
        var sign = System.Drawing.Rectangle.FromLTRB(Across(around.Left), Down(around.Top), Across(words.BoundingRectangle.Left), Down(around.Bottom));
        int edge = sign.Width / 6;   // half way to the sign, well past the edge
        sign.Inflate(-edge, -edge);
        sign.Intersect(new System.Drawing.Rectangle(0, 0, bitmap.Width, bitmap.Height));
        return Pixels(bitmap, sign, colour);
    }

    /// <summary>The same in what is just above some words, as wide as they are and twice as tall: where a mark over a title is.</summary>
    public static int PixelsJustAbove(AutomationElement window, AutomationElement words, System.Drawing.Color colour)
    {
        using var bitmap = Of(window);
        if (bitmap is null) return 0;
        var whole = window.BoundingRectangle;
        var title = words.BoundingRectangle;
        if (whole.IsEmpty || title.IsEmpty) return 0;
        int Across(int place) => (int)((long)(place - whole.Left) * bitmap.Width / whole.Width);
        int Down(int place) => (int)((long)(place - whole.Top) * bitmap.Height / whole.Height);
        var above = System.Drawing.Rectangle.FromLTRB(Across(title.Left), Down(title.Top - 2 * title.Height), Across(title.Right), Down(title.Top));
        above.Intersect(new System.Drawing.Rectangle(0, 0, bitmap.Width, bitmap.Height));
        return Pixels(bitmap, above, colour);
    }

    private const int Hair = 6;

    private static int Pixels(System.Drawing.Bitmap bitmap, System.Drawing.Rectangle area, System.Drawing.Color colour, int within = Hair)
    {
        int found = 0;
        for (int y = area.Top; y < area.Bottom; y++)
            for (int x = area.Left; x < area.Right; x++)
            {
                var here = bitmap.GetPixel(x, y);
                if (Math.Abs(here.R - colour.R) <= within && Math.Abs(here.G - colour.G) <= within && Math.Abs(here.B - colour.B) <= within) found++;
            }
        return found;
    }

    /// <summary>The window as it draws itself, or null when it is gone.</summary>
    private static System.Drawing.Bitmap? Of(AutomationElement window)
    {
        // This process is not DPI-aware, so the thread is, for the picture alone.
        IntPtr previous = SetThreadDpiAwarenessContext(new IntPtr(-4));
        try
        {
            IntPtr handle = window.Properties.NativeWindowHandle.Value;
            if (!GetWindowRect(handle, out var edges)) return null;
            var bitmap = new System.Drawing.Bitmap(edges.Right - edges.Left, edges.Bottom - edges.Top);
            using (var graphics = System.Drawing.Graphics.FromImage(bitmap))
            {
                IntPtr drawing = graphics.GetHdc();
                bool drawn;
                try { drawn = PrintWindow(handle, drawing, WithItsFullContent); }
                finally { graphics.ReleaseHdc(drawing); }
                Assert.True(drawn, "the window could not be drawn for a picture");
            }
            return bitmap;
        }
        finally { SetThreadDpiAwarenessContext(previous); }
    }
}
