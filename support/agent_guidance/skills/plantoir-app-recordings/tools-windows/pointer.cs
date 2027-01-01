// pointer: moves the real pointer smoothly to a place INSIDE one window and
// clicks there. The place is in the pixels of that window's still, from its
// top left corner. If anything but that window is at the place, nothing is
// pressed, and it says so. Built into window.exe: see window.cs.
//
// Usage: window click handle x y
//
// A menu or a list that an app drops down is a window of its own: list the
// app's windows again while it is open, and click in it by its own handle.
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

public static class Pointer
{
    [StructLayout(LayoutKind.Sequential)]
    public struct Place { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    public struct Mouse { public int X, Y; public uint Data, Flags, Time; public IntPtr Extra; }

    [StructLayout(LayoutKind.Sequential)]
    public struct Input { public uint Kind; public Mouse Mouse; }

    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(Place place);
    [DllImport("user32.dll")] private static extern bool IsWindowEnabled(IntPtr window);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out Place place);
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int which);
    [DllImport("user32.dll", SetLastError = true)] private static extern uint SendInput(uint count, Input[] inputs, int size);

    private const uint Move = 0x0001, Down = 0x0002, Up = 0x0004, WholeDesktop = 0x4000, Absolute = 0x8000;

    public static int Click(IntPtr window, int x, int y)
    {
        OneWindow.MustBe(window);
        OneWindow.Edges frame = OneWindow.FrameOf(window);
        if (x < 0 || y < 0 || x >= frame.Right - frame.Left || y >= frame.Bottom - frame.Top)
            throw new Refused("The place " + x + ", " + y + " is not in the window, which is " +
                              (frame.Right - frame.Left) + " by " + (frame.Bottom - frame.Top) + ". Nothing was pressed.");
        var target = new Place { X = frame.Left + x, Y = frame.Top + y };
        MustBeAt(window, target);
        GlideTo(target);
        // A short pause before the click, and a press long enough to see.
        Thread.Sleep(120);
        // Asked again with the pointer there: something may have come up on the way.
        MustBeAt(window, target);
        // The place goes with the press and with the release, so a nudge of the mouse cannot move either.
        Send(target, Down);
        try { Thread.Sleep(90); }
        finally { Send(target, Up); }
        Console.WriteLine("clicked");
        return 0;
    }

    /// <summary>That window, and no other, would get a click at the place.</summary>
    private static void MustBeAt(IntPtr window, Place place)
    {
        if (!IsWindowEnabled(window))
            throw new Refused("The window " + window.ToInt64() + " is waiting for another window of its app. Nothing was pressed.");
        IntPtr there = OneWindow.RootOf(WindowFromPoint(place));
        if (there != window) throw new Refused(InTheWay(there));
        // WindowFromPoint looks straight through a window that is waiting for its own dialog.
        foreach (IntPtr above in OneWindow.FrontToBack())
        {
            if (above == window) return;
            if (IsWindowEnabled(above) || !OneWindow.IsShowing(above)) continue;
            OneWindow.Edges edges = OneWindow.FrameOf(above);
            if (place.X >= edges.Left && place.X < edges.Right && place.Y >= edges.Top && place.Y < edges.Bottom)
                throw new Refused(InTheWay(above));
        }
    }

    /// <summary>Names the program, never the other window's title: a title can hold a person's name.</summary>
    private static string InTheWay(IntPtr other)
    {
        string program = "another program";
        try { using (Process process = Process.GetProcessById((int)OneWindow.ProcessOf(other))) program = process.ProcessName; }
        catch (ArgumentException) { }
        return "Another window, " + other.ToInt64() + " of " + program + ", is at that place. Nothing was pressed.";
    }

    /// <summary>About a third of a second, so viewers can follow it.</summary>
    private static void GlideTo(Place target)
    {
        Place start;
        if (!GetCursorPos(out start)) start = target;
        const int steps = 20;
        for (int step = 1; step <= steps; step++)
        {
            double fraction = (double)step / steps;
            double eased = fraction * fraction * (3 - 2 * fraction);
            Send(new Place { X = start.X + (int)Math.Round((target.X - start.X) * eased), Y = start.Y + (int)Math.Round((target.Y - start.Y) * eased) }, 0);
            Thread.Sleep(16);
        }
    }

    private static void Send(Place place, uint button)
    {
        // Windows counts 65536 steps across all the displays together; rounded up, a step falls on the very pixel.
        const int left = 76, top = 77, width = 78, height = 79;   // SM_XVIRTUALSCREEN and the next three
        var input = new Input();   // kind 0: the mouse
        input.Mouse.X = (int)Math.Ceiling((place.X - GetSystemMetrics(left)) * 65536.0 / GetSystemMetrics(width));
        input.Mouse.Y = (int)Math.Ceiling((place.Y - GetSystemMetrics(top)) * 65536.0 / GetSystemMetrics(height));
        input.Mouse.Flags = Move | Absolute | WholeDesktop | button;
        if (SendInput(1, new[] { input }, Marshal.SizeOf(typeof(Input))) != 1)
            throw new Win32Exception(Marshal.GetLastWin32Error());
    }
}
